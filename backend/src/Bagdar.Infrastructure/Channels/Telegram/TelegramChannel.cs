using System.Net.Http.Json;
using System.Text.Json;
using Bagdar.Domain.Conversations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bagdar.Infrastructure.Channels.Telegram;

/// <summary>Бот Telegram по данным getMe.</summary>
public sealed record TelegramBot(string Id, string Username, string FirstName);

/// <summary>Ответ getUpdates: новые update или текст ошибки с кодом Telegram (401 — токен отозван, 409 — бот занят вебхуком или другим опросом).</summary>
public sealed record TelegramUpdatesResult(IReadOnlyList<JsonElement> Updates, string? Error, int? ErrorCode);

/// <summary>
/// Telegram Bot API (раздел 11, CH-11.6): проверка токена, отправка текста, приём через вебхук или getUpdates.
/// Токен бота входит в адрес запроса, поэтому логирование HTTP-клиента для этого канала выключено (см. DependencyInjection),
/// а в свои логи пишется только id бота.
/// </summary>
public sealed partial class TelegramChannel(
    HttpClient http,
    ChannelSecrets secrets,
    IOptions<TelegramOptions> options,
    ILogger<TelegramChannel> logger) : IMessagingChannel
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);
    private static readonly string[] AllowedUpdates = ["message"];
    private readonly TelegramOptions _options = options.Value;

    public Channel Channel => Channel.Telegram;

    /// <summary>Серверных ключей у Telegram нет: токен бота приносит каждый бизнес сам.</summary>
    public bool IsConfigured => true;

    public Task<ChannelSendResult> SendTextAsync(ChannelAccount account, string recipientId, string text, CancellationToken ct) =>
        SendAsync(account, recipientId, new { chat_id = recipientId, text }, ct);

    /// <summary>Кнопки под полем ввода: нажатие отправляет боту обычное сообщение с этим текстом.</summary>
    public Task<ChannelSendResult> SendChoicesAsync(ChannelAccount account, string recipientId, string text, IReadOnlyList<string> choices, CancellationToken ct) =>
        SendAsync(
            account,
            recipientId,
            new
            {
                chat_id = recipientId,
                text,
                reply_markup = new { keyboard = new[] { choices.Select(c => new { text = c }) }, resize_keyboard = true, one_time_keyboard = true },
            },
            ct);

    private async Task<ChannelSendResult> SendAsync(ChannelAccount account, string recipientId, object payload, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(account);
        var token = secrets.Unprotect(account.EncryptedToken);
        if (token is null)
        {
            return ChannelSendResult.Fail("Токен бота не удалось прочитать. Подключите бота заново в Настройках");
        }

        var (result, error, code) = await CallAsync(token, "sendMessage", payload, CallTimeout, ct);
        if (result is not { } sent)
        {
            LogSendFailed(logger, account.ExternalId, code ?? 0, error ?? "нет ответа");
            return ChannelSendResult.Fail(error ?? "Telegram не ответил");
        }

        return sent.TryGetProperty("message_id", out var id) && id.TryGetInt64(out var messageId)
            ? ChannelSendResult.Ok(TelegramUpdate.ExternalId(account.ExternalId, recipientId, messageId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            : ChannelSendResult.Fail("Telegram не вернул идентификатор сообщения");
    }

    /// <summary>Проверить токен: getMe. Ошибка — понятным текстом.</summary>
    public async Task<(TelegramBot? Bot, string? Error)> GetMeAsync(string token, CancellationToken ct)
    {
        var (result, error, _) = await CallAsync(token, "getMe", new { }, CallTimeout, ct);
        if (result is not { } me)
        {
            return (null, error);
        }

        var id = me.TryGetProperty("id", out var idElement) && idElement.TryGetInt64(out var botId) ? botId : (long?)null;
        var username = me.TryGetProperty("username", out var u) ? u.GetString() : null;
        var firstName = me.TryGetProperty("first_name", out var f) ? f.GetString() : null;
        var isBot = me.TryGetProperty("is_bot", out var b) && b.ValueKind == JsonValueKind.True;
        return id is null || username is null || !isBot
            ? (null, "Telegram не вернул данные бота")
            : (new TelegramBot(id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), username, firstName ?? username), null);
    }

    /// <summary>Новые update с offset. Telegram держит запрос до PollTimeoutSeconds, если сообщений нет.</summary>
    public async Task<TelegramUpdatesResult> GetUpdatesAsync(string token, long? offset, CancellationToken ct)
    {
        var timeout = TimeSpan.FromSeconds(_options.PollTimeoutSeconds + 15);
        var (result, error, code) = await CallAsync(
            token,
            "getUpdates",
            new { offset, timeout = _options.PollTimeoutSeconds, allowed_updates = AllowedUpdates },
            timeout,
            ct);
        return result is { ValueKind: JsonValueKind.Array } updates
            ? new TelegramUpdatesResult([.. updates.EnumerateArray().Select(u => u.Clone())], null, null)
            : new TelegramUpdatesResult([], error ?? "Telegram вернул не список", code);
    }

    /// <summary>Включить вебхук: Telegram будет присылать сообщения на url с заголовком X-Telegram-Bot-Api-Secret-Token.</summary>
    public async Task<string?> SetWebhookAsync(string token, Uri url, string secret, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(url);
        var (result, error, _) = await CallAsync(
            token,
            "setWebhook",
            new { url = url.ToString(), secret_token = secret, allowed_updates = AllowedUpdates },
            CallTimeout,
            ct);
        return result is null ? error : null;
    }

    /// <summary>Выключить вебхук, чтобы работал getUpdates. Необработанные сообщения Telegram сохраняет.</summary>
    public async Task<string?> DeleteWebhookAsync(string token, CancellationToken ct)
    {
        var (result, error, _) = await CallAsync(token, "deleteWebhook", new { drop_pending_updates = false }, CallTimeout, ct);
        return result is null ? error : null;
    }

    private async Task<(JsonElement? Result, string? Error, int? Code)> CallAsync(string token, string method, object body, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var response = await http.PostAsJsonAsync(new Uri($"{_options.ApiBaseUrl.TrimEnd('/')}/bot{token}/{method}"), body, cts.Token);
            var text = await response.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True && root.TryGetProperty("result", out var result))
            {
                return (result.Clone(), null, null);
            }

            var code = root.TryGetProperty("error_code", out var c) && c.TryGetInt32(out var number) ? number : (int)response.StatusCode;
            var description = root.TryGetProperty("description", out var d) ? d.GetString() : null;
            return (null, Explain(code, description), code);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "Telegram не ответил вовремя", null);
        }
        catch (HttpRequestException)
        {
            return (null, "Нет связи с Telegram", null);
        }
        catch (JsonException)
        {
            return (null, "Telegram ответил не в формате Bot API", null);
        }
    }

    private static string Explain(int code, string? description) => code switch
    {
        401 or 404 => "Telegram не принял токен: он неверный или его отозвали в @BotFather",
        403 when description?.Contains("blocked", StringComparison.OrdinalIgnoreCase) == true => "Клиент заблокировал бота",
        409 => "Бот уже получает сообщения в другом месте: вебхуком или другим сервером",
        429 => "Telegram просит отправлять реже",
        _ => $"Telegram: {description ?? code.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram send failed for bot {BotId}: {Code} {Error}")]
    private static partial void LogSendFailed(ILogger logger, string botId, int code, string error);
}
