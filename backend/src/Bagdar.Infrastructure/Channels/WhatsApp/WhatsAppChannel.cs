using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bagdar.Domain.Conversations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bagdar.Infrastructure.Channels.WhatsApp;

/// <summary>Номер WhatsApp в Meta: как его видят клиенты и подтверждённое имя.</summary>
public sealed record WhatsAppPhoneInfo(string DisplayPhoneNumber, string? VerifiedName);

/// <summary>WhatsApp Cloud API: отправка текста и проверка номера (раздел 11).</summary>
public sealed partial class WhatsAppChannel(HttpClient http, IOptions<WhatsAppOptions> options, ILogger<WhatsAppChannel> logger) : IMessagingChannel
{
    private readonly WhatsAppOptions _options = options.Value;

    public Channel Channel => Channel.WhatsApp;

    public bool IsConfigured => _options.IsConfigured;

    public async Task<ChannelSendResult> SendTextAsync(ChannelAccount account, string recipientId, string text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (!IsConfigured)
        {
            return ChannelSendResult.Fail("WhatsApp не настроен на сервере");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, Url($"{account.ExternalId}/messages"))
        {
            Content = JsonContent.Create(new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                to = recipientId,
                type = "text",
                text = new { preview_url = false, body = text },
            }),
        };
        Authorize(request);

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var error = ErrorMessage(body) ?? $"Meta ответила {(int)response.StatusCode}";
            LogSendFailed(logger, account.ExternalId, (int)response.StatusCode, error);
            return ChannelSendResult.Fail(error);
        }

        using var doc = JsonDocument.Parse(body);
        var id = doc.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0
            ? messages[0].GetProperty("id").GetString()
            : null;
        return id is null ? ChannelSendResult.Fail("Meta не вернула идентификатор сообщения") : ChannelSendResult.Ok(id);
    }

    /// <summary>Номер по Phone number ID. Null и текст ошибки — если номера нет или нет доступа.</summary>
    public async Task<(WhatsAppPhoneInfo? Info, string? Error)> GetPhoneNumberAsync(string phoneNumberId, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            return (null, "WhatsApp не настроен на сервере");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, Url($"{phoneNumberId}?fields=display_phone_number,verified_name"));
        Authorize(request);
        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            return (null, ErrorMessage(body) ?? $"Meta ответила {(int)response.StatusCode}");
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var display = root.TryGetProperty("display_phone_number", out var d) ? d.GetString() : null;
        var verified = root.TryGetProperty("verified_name", out var v) ? v.GetString() : null;
        return display is null ? (null, "Meta не вернула номер телефона") : (new WhatsAppPhoneInfo(display, verified), null);
    }

    private Uri Url(string path) =>
        new($"{_options.GraphBaseUrl.TrimEnd('/')}/{_options.GraphApiVersion}/{path}");

    private void Authorize(HttpRequestMessage request) =>
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);

    /// <summary>Текст ошибки Graph API: error.error_user_msg или error.message.</summary>
    private static string? ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("error", out var error))
            {
                return null;
            }

            foreach (var field in new[] { "error_user_msg", "message" })
            {
                if (error.TryGetProperty(field, out var value) && value.GetString() is { Length: > 0 } text)
                {
                    return text;
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp send failed for phone number {PhoneNumberId}: {StatusCode} {Error}")]
    private static partial void LogSendFailed(ILogger logger, string phoneNumberId, int statusCode, string error);
}
