using System.Diagnostics;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Options;

namespace Bagdar.Agent.Llm;

/// <summary>
/// Модель ИИ (раздел 7, принцип 7: заменяема за ILlmClient). Сейчас — Claude через официальный SDK Anthropic.
/// Настройки — только из .env или окружения: Llm__ApiKey, Llm__Model. Без них агент выключен.
/// </summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    public string? ApiKey { get; set; }

    /// <summary>Модель Claude, например claude-opus-5-5. Выбирается по набору из 30 задач (AI-7.7).</summary>
    public string? Model { get; set; }

    /// <summary>Сколько секунд ждать ответа модели. Цель ТЗ — ответ клиенту до 15 секунд (PERF-02).</summary>
    public int TimeoutSeconds { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);

    public bool IsConsistent =>
        IsConfigured || (string.IsNullOrWhiteSpace(ApiKey) && string.IsNullOrWhiteSpace(Model));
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

/// <summary>
/// Claude через официальный SDK Anthropic (Messages API). Системные сообщения уходят в system,
/// остальные — по порядку. Ответ — один JSON-объект: правило в system, текст вырезается от первой «{» до последней «}».
/// </summary>
public sealed class AnthropicLlmClient : ILlmClient, IDisposable
{
    private const string JsonRule =
        "\n\nФормат ответа: только один JSON-объект по описанной схеме, без пояснений до или после и без обёртки ```.";

    private readonly LlmOptions _options;
    private readonly AnthropicClient? _client;

    public AnthropicLlmClient(IOptions<LlmOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        if (_options.IsConfigured)
        {
            // SDK сам повторяет 429 и 5xx; один повтор, чтобы клиент не ждал дольше цели в 15 секунд (PERF-02)
            _client = new AnthropicClient
            {
                ApiKey = _options.ApiKey,
                Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds),
                MaxRetries = 1,
            };
        }
    }

    public bool IsConfigured => _client is not null;

    public string? Model => _options.Model;

    public async Task<LlmResponse> CompleteJsonAsync(IReadOnlyList<LlmMessage> messages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(messages);
        if (_client is null)
        {
            throw new LlmException("Модель ИИ не настроена: задайте Llm__ApiKey и Llm__Model");
        }

        var system = string.Join("\n\n", messages.Where(m => m.Role == "system").Select(m => m.Content)) + JsonRule;
        List<MessageParam> turns = [];
        foreach (var m in messages.Where(m => m.Role != "system"))
        {
            turns.Add(m.Role == "assistant"
                ? new AssistantMessageParam { Content = m.Content }
                : new UserMessageParam { Content = m.Content });
        }

        var watch = Stopwatch.StartNew();
        Message response;
        try
        {
            response = await _client.Messages.Create(
                new MessageCreateParams
                {
                    Model = _options.Model!,
                    MaxTokens = 16000,
                    System = system,
                    // Ответы клиентам и короткие выводы: низкое усилие держит задержку в пределах цели
                    OutputConfig = new OutputConfig { Effort = Effort.Low },
                    Messages = turns,
                },
                ct);
        }
        catch (AnthropicRateLimitException e)
        {
            throw new LlmRateLimitException($"Claude ограничил частоту запросов: {e.Message}", TimeSpan.FromSeconds(5));
        }
        catch (Exception e) when (e is AnthropicException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new LlmException($"Claude не ответил вовремя или вернул ошибку: {e.Message}", e);
        }

        if (response.StopReason == "refusal")
        {
            throw new LlmException("Claude отказался отвечать на этот запрос");
        }

        var text = string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        return new LlmResponse(
            ExtractJson(text),
            _options.Model!,
            (int)response.Usage.InputTokens,
            (int)response.Usage.OutputTokens,
            watch.Elapsed);
    }

    /// <summary>Текст от первой «{» до последней «}»; без скобок — как есть, разбор упадёт и сработает повтор.</summary>
    public static string ExtractJson(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : text.Trim();
    }

    public void Dispose() => (_client as IDisposable)?.Dispose();
}
