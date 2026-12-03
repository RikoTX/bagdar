using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Bagdar.Agent.Llm;

/// <summary>
/// Модель ИИ (раздел 7, принцип 7: заменяема). Любой провайдер с OpenAI-совместимым API: Groq, OpenRouter, локальный Ollama.
/// Настройки — только из .env или окружения: Llm__BaseUrl, Llm__ApiKey, Llm__Model. Без них агент выключен.
/// </summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    /// <summary>Адрес OpenAI-совместимого API, например https://api.groq.com/openai/v1.</summary>
    public string? BaseUrl { get; set; }

    public string? ApiKey { get; set; }

    /// <summary>Модель у провайдера. Выбирается по набору из 30 задач (AI-7.7).</summary>
    public string? Model { get; set; }

    /// <summary>Сколько секунд ждать ответа модели. Цель ТЗ — ответ клиенту до 15 секунд (PERF-02).</summary>
    public int TimeoutSeconds { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);

    public bool IsConsistent =>
        IsConfigured || (string.IsNullOrWhiteSpace(BaseUrl) && string.IsNullOrWhiteSpace(ApiKey) && string.IsNullOrWhiteSpace(Model));
}

public sealed record LlmMessage(string Role, string Content)
{
    public static LlmMessage System(string content) => new("system", content);

    public static LlmMessage User(string content) => new("user", content);

    public static LlmMessage Assistant(string content) => new("assistant", content);
}

/// <summary>Ответ модели и расход: для журнала ai_calls (AI-7.1.8).</summary>
public sealed record LlmResponse(string Content, string Model, int InputTokens, int OutputTokens, TimeSpan Latency);

/// <summary>Сбой обращения к модели: сеть, лимит, ошибка провайдера.</summary>
public class LlmException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Провайдер ограничил частоту запросов (429). RetryAfter — сколько ждать.</summary>
public sealed class LlmRateLimitException(string message, TimeSpan retryAfter) : LlmException(message)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>Клиент модели ИИ. Ответ всегда JSON-объектом (structured output, AI-7.1.5).</summary>
public interface ILlmClient
{
    bool IsConfigured { get; }

    string? Model { get; }

    Task<LlmResponse> CompleteJsonAsync(IReadOnlyList<LlmMessage> messages, CancellationToken ct);
}

/// <summary>OpenAI-совместимый API: POST {BaseUrl}/chat/completions с response_format json_object.</summary>
public sealed class OpenAiCompatibleLlmClient(HttpClient http, IOptions<LlmOptions> options) : ILlmClient
{
    private readonly LlmOptions _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public string? Model => _options.Model;

    /// <summary>Сколько ждать при лимите провайдера (429) перед одним повтором. Дольше — отвечает человек.</summary>
    private static readonly TimeSpan MaxRateLimitWait = TimeSpan.FromSeconds(20);

    public async Task<LlmResponse> CompleteJsonAsync(IReadOnlyList<LlmMessage> messages, CancellationToken ct)
    {
        // Лимит токенов в минуту (бесплатный тариф Groq): ждём и повторяем, пока общее ожидание не больше MaxRateLimitWait
        var waited = TimeSpan.Zero;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SendOnceAsync(messages, ct);
            }
            catch (LlmRateLimitException e)
            {
                var wait = e.RetryAfter > TimeSpan.FromSeconds(2 * attempt) ? e.RetryAfter : TimeSpan.FromSeconds(2 * attempt);
                if (waited + wait > MaxRateLimitWait)
                {
                    throw;
                }

                waited += wait;
                await Task.Delay(wait, ct);
            }
        }
    }

    private async Task<LlmResponse> SendOnceAsync(IReadOnlyList<LlmMessage> messages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (!IsConfigured)
        {
            throw new LlmException("Модель ИИ не настроена: задайте Llm__BaseUrl, Llm__ApiKey и Llm__Model");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{_options.BaseUrl!.TrimEnd('/')}/chat/completions"))
        {
            Content = JsonContent.Create(new
            {
                model = _options.Model,
                messages = messages.Select(m => new { role = m.Role, content = m.Content }),
                temperature = 0.2,
                response_format = new { type = "json_object" },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        var watch = Stopwatch.StartNew();
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, timeout.Token);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new LlmException("Модель ИИ не ответила вовремя или недоступна", e);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                var wait = response.Headers.RetryAfter?.Delta
                    ?? (double.TryParse(response.Headers.TryGetValues("retry-after", out var values) ? values.FirstOrDefault() : null, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                        ? TimeSpan.FromSeconds(seconds)
                        : TimeSpan.FromSeconds(5));
                throw new LlmRateLimitException($"Провайдер модели ответил 429: {Shorten(body)}", wait + TimeSpan.FromMilliseconds(500));
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new LlmException($"Провайдер модели ответил {(int)response.StatusCode}: {Shorten(body)}");
            }

            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                var content = root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
                var usage = root.TryGetProperty("usage", out var u) ? u : default;
                return new LlmResponse(
                    content,
                    root.TryGetProperty("model", out var model) ? model.GetString() ?? _options.Model! : _options.Model!,
                    usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty("prompt_tokens", out var input) ? input.GetInt32() : 0,
                    usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty("completion_tokens", out var output) ? output.GetInt32() : 0,
                    watch.Elapsed);
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or IndexOutOfRangeException or InvalidOperationException)
            {
                throw new LlmException($"Непонятный ответ провайдера модели: {Shorten(body)}", e);
            }
        }
    }

    private static string Shorten(string text) => text.Length > 300 ? text[..300] : text;
}
