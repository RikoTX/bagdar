using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bagdar.Infrastructure.Channels.Telegram;

/// <summary>Входящее сообщение клиента из личного чата с ботом.</summary>
public sealed record TelegramInboundMessage(
    long UpdateId,
    string ChatId,
    string UserId,
    string? Name,
    string? Username,
    string MessageId,
    DateTimeOffset SentAt,
    string Text,
    string? SharedPhone);

/// <summary>
/// Разбор update из Telegram Bot API (раздел 11). Берутся только новые сообщения людей в личном чате с ботом:
/// группы, каналы, правки и сообщения других ботов пропускаются. Медиа превращаются в подпись вида «[фото] подпись».
/// </summary>
public static class TelegramUpdate
{
    /// <summary>Событие для очереди webhook_events: канал бизнеса и сырой update без изменений.</summary>
    public static string Wrap(Guid channelAccountId, JsonElement update) =>
        new JsonObject
        {
            ["channelAccountId"] = channelAccountId.ToString(),
            ["update"] = JsonNode.Parse(update.GetRawText()),
        }.ToJsonString();

    /// <summary>Канал бизнеса и update из события очереди. Null — событие не в этом формате.</summary>
    public static (Guid ChannelAccountId, TelegramInboundMessage? Message)? Unwrap(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("channelAccountId", out var idElement)
            || !Guid.TryParse(idElement.GetString(), out var accountId)
            || !root.TryGetProperty("update", out var update))
        {
            return null;
        }

        return (accountId, Parse(update));
    }

    public static TelegramInboundMessage? Parse(JsonElement update)
    {
        if (update.ValueKind != JsonValueKind.Object
            || !update.TryGetProperty("message", out var message)
            || message.ValueKind != JsonValueKind.Object
            || Long(update, "update_id") is not { } updateId)
        {
            return null;
        }

        if (String(message, "chat", "type") != "private"
            || Long(message, "chat", "id") is not { } chatId
            || Long(message, "from", "id") is not { } userId
            || Bool(message, "from", "is_bot")
            || Long(message, "message_id") is not { } messageId)
        {
            return null;
        }

        var name = string.Join(' ', new[] { String(message, "from", "first_name"), String(message, "from", "last_name") }
            .Where(part => !string.IsNullOrWhiteSpace(part)));
        var sentAt = Long(message, "date") is { } date ? DateTimeOffset.FromUnixTimeSeconds(date) : DateTimeOffset.UtcNow;

        // Клиент поделился своим номером кнопкой «Отправить контакт» — это его телефон
        string? sharedPhone = null;
        if (Long(message, "contact", "user_id") == userId && String(message, "contact", "phone_number") is { Length: > 0 } phone)
        {
            var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
            sharedPhone = digits.Length is >= 10 and <= 15 ? "+" + digits : null;
        }

        return new TelegramInboundMessage(
            updateId,
            chatId.ToString(CultureInfo.InvariantCulture),
            userId.ToString(CultureInfo.InvariantCulture),
            name.Length > 0 ? name : null,
            String(message, "from", "username"),
            messageId.ToString(CultureInfo.InvariantCulture),
            sentAt,
            MessageText(message),
            sharedPhone);
    }

    /// <summary>Идентификатор сообщения в Bagdar: id сообщения в Telegram уникален только внутри чата одного бота.</summary>
    public static string ExternalId(string botId, string chatId, string messageId) => $"tg:{botId}:{chatId}:{messageId}";

    private static string MessageText(JsonElement message)
    {
        if (String(message, "text") is { } text)
        {
            return text;
        }

        var label = Has(message, "photo") ? "[фото]"
            : Has(message, "video") ? "[видео]"
            : Has(message, "video_note") ? "[видеосообщение]"
            : Has(message, "animation") ? "[GIF]"
            : Has(message, "document") ? "[документ]"
            : Has(message, "voice") ? "[голосовое сообщение]"
            : Has(message, "audio") ? "[аудио]"
            : Has(message, "sticker") ? $"[стикер {String(message, "sticker", "emoji")}]".Replace(" ]", "]", StringComparison.Ordinal)
            : Has(message, "location") ? "[геолокация]"
            : Has(message, "contact") ? "[контакт]"
            : Has(message, "poll") ? "[опрос]"
            : "[сообщение]";

        return String(message, "caption") is { Length: > 0 } caption ? $"{label} {caption}" : label;
    }

    private static bool Has(JsonElement element, string name) => element.TryGetProperty(name, out _);

    private static JsonElement? Find(JsonElement element, string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }

        return current;
    }

    private static string? String(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static long? Long(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    private static bool Bool(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.True };
}
