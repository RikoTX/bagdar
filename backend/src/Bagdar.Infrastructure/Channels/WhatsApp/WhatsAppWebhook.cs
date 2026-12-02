using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bagdar.Infrastructure.Channels.WhatsApp;

/// <summary>Входящее сообщение клиента из вебхука WhatsApp, приведённое к единому виду.</summary>
public sealed record WhatsAppInboundMessage(
    string PhoneNumberId,
    string WaId,
    string? ContactName,
    string ExternalId,
    DateTimeOffset SentAt,
    string Text);

/// <summary>Изменение статуса доставки исходящего сообщения: sent, delivered, read, failed.</summary>
public sealed record WhatsAppStatusUpdate(string PhoneNumberId, string ExternalId, string Status, DateTimeOffset At, string? Error);

public sealed record WhatsAppWebhookPayload(IReadOnlyList<WhatsAppInboundMessage> Messages, IReadOnlyList<WhatsAppStatusUpdate> Statuses);

/// <summary>Проверка подписи и разбор вебхука WhatsApp Cloud API (раздел 11).</summary>
public static class WhatsAppWebhook
{
    /// <summary>
    /// Подпись X-Hub-Signature-256: «sha256=» + HMAC-SHA256 тела запроса на секрете приложения в hex.
    /// Сравнение за постоянное время.
    /// </summary>
    public static bool IsSignatureValid(ReadOnlySpan<byte> body, string? signatureHeader, string appSecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appSecret);
        const string prefix = "sha256=";
        if (string.IsNullOrWhiteSpace(signatureHeader) || !signatureHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        byte[] expected;
        try
        {
            expected = Convert.FromHexString(signatureHeader[prefix.Length..].Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), body);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>
    /// Сообщения и статусы из тела вебхука. Неизвестные поля пропускаются.
    /// Не текстовые сообщения (фото, голос) пока сохраняются пометкой о типе: содержимое не скачиваем.
    /// </summary>
    public static WhatsAppWebhookPayload Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var messages = new List<WhatsAppInboundMessage>();
        var statuses = new List<WhatsAppStatusUpdate>();

        using var doc = JsonDocument.Parse(json);
        foreach (var entry in Array(doc.RootElement, "entry"))
        {
            foreach (var change in Array(entry, "changes"))
            {
                if (!change.TryGetProperty("value", out var value))
                {
                    continue;
                }

                var phoneNumberId = String(value, "metadata", "phone_number_id");
                if (phoneNumberId is null)
                {
                    continue;
                }

                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var contact in Array(value, "contacts"))
                {
                    if (String(contact, "wa_id") is { } waId && String(contact, "profile", "name") is { } name)
                    {
                        names[waId] = name;
                    }
                }

                foreach (var message in Array(value, "messages"))
                {
                    var from = String(message, "from");
                    var id = String(message, "id");
                    if (from is null || id is null)
                    {
                        continue;
                    }

                    messages.Add(new WhatsAppInboundMessage(
                        phoneNumberId,
                        from,
                        names.GetValueOrDefault(from),
                        id,
                        Timestamp(message),
                        MessageText(message)));
                }

                foreach (var status in Array(value, "statuses"))
                {
                    var id = String(status, "id");
                    var state = String(status, "status");
                    if (id is null || state is null)
                    {
                        continue;
                    }

                    var error = Array(status, "errors").Select(e => String(e, "title") ?? String(e, "message")).FirstOrDefault(e => e is not null);
                    statuses.Add(new WhatsAppStatusUpdate(phoneNumberId, id, state, Timestamp(status), error));
                }
            }
        }

        return new WhatsAppWebhookPayload(messages, statuses);
    }

    private static string MessageText(JsonElement message)
    {
        var type = String(message, "type") ?? "unknown";
        return type switch
        {
            "text" => String(message, "text", "body") ?? string.Empty,
            "button" => String(message, "button", "text") ?? "[нажата кнопка]",
            "interactive" => String(message, "interactive", "button_reply", "title")
                ?? String(message, "interactive", "list_reply", "title")
                ?? "[ответ в интерактивном сообщении]",
            "image" => Caption(message, "image", "[фото]"),
            "video" => Caption(message, "video", "[видео]"),
            "document" => Caption(message, "document", "[документ]"),
            "audio" => "[голосовое сообщение]",
            "sticker" => "[стикер]",
            "location" => "[геолокация]",
            "contacts" => "[контакт]",
            _ => $"[сообщение типа {type}]",
        };
    }

    private static string Caption(JsonElement message, string type, string label) =>
        String(message, type, "caption") is { Length: > 0 } caption ? $"{label} {caption}" : label;

    private static DateTimeOffset Timestamp(JsonElement element) =>
        String(element, "timestamp") is { } ts && long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.UtcNow;

    private static JsonElement[] Array(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array
            ? [.. array.EnumerateArray()]
            : [];

    private static string? String(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var name in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }

        return current.ValueKind == JsonValueKind.String ? current.GetString() : null;
    }
}
