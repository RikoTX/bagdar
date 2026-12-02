using System.Security.Cryptography;
using System.Text;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Channels.WhatsApp;

namespace Bagdar.Api.Tests;

/// <summary>WhatsApp и «Входящие» (раздел 11, 6.2, 6.3): подпись вебхука, разбор, 24-часовое окно, правила лида.</summary>
public class WhatsAppInboxTests
{
    private const string AppSecret = "app-secret-for-tests";

    private const string TextMessage = """
        {
          "object": "whatsapp_business_account",
          "entry": [{
            "id": "WABA_ID",
            "changes": [{
              "field": "messages",
              "value": {
                "messaging_product": "whatsapp",
                "metadata": { "display_phone_number": "77001234567", "phone_number_id": "123456789012345" },
                "contacts": [{ "profile": { "name": "Айгерим" }, "wa_id": "77011112233" }],
                "messages": [
                  { "from": "77011112233", "id": "wamid.TEXT1", "timestamp": "1764691200", "type": "text", "text": { "body": "Сколько стоит платье?" } },
                  { "from": "77011112233", "id": "wamid.IMG1", "timestamp": "1764691260", "type": "image", "image": { "caption": "вот это" } },
                  { "from": "77011112233", "id": "wamid.VOICE1", "timestamp": "1764691270", "type": "audio", "audio": { "id": "1" } }
                ]
              }
            }]
          }]
        }
        """;

    private const string Statuses = """
        {
          "entry": [{
            "changes": [{
              "value": {
                "metadata": { "phone_number_id": "123456789012345" },
                "statuses": [
                  { "id": "wamid.OUT1", "status": "delivered", "timestamp": "1764691300", "recipient_id": "77011112233" },
                  { "id": "wamid.OUT2", "status": "failed", "timestamp": "1764691301", "errors": [{ "code": 131047, "title": "Re-engagement message" }] }
                ]
              }
            }]
          }]
        }
        """;

    [Fact]
    public void ValidSignatureIsAccepted()
    {
        var body = Encoding.UTF8.GetBytes(TextMessage);

        Assert.True(WhatsAppWebhook.IsSignatureValid(body, Sign(body), AppSecret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha1=abc")]
    [InlineData("sha256=nothex")]
    [InlineData("sha256=0000000000000000000000000000000000000000000000000000000000000000")]
    public void BadSignatureIsRejected(string? header)
    {
        Assert.False(WhatsAppWebhook.IsSignatureValid(Encoding.UTF8.GetBytes(TextMessage), header, AppSecret));
    }

    [Fact]
    public void ChangedBodyBreaksSignature()
    {
        var signature = Sign(Encoding.UTF8.GetBytes(TextMessage));

        Assert.False(WhatsAppWebhook.IsSignatureValid(Encoding.UTF8.GetBytes(TextMessage.Replace("платье", "пальто", StringComparison.Ordinal)), signature, AppSecret));
    }

    [Fact]
    public void ParsesTextAndMediaMessages()
    {
        var payload = WhatsAppWebhook.Parse(TextMessage);

        Assert.Empty(payload.Statuses);
        Assert.Collection(
            payload.Messages,
            m =>
            {
                Assert.Equal("123456789012345", m.PhoneNumberId);
                Assert.Equal("77011112233", m.WaId);
                Assert.Equal("Айгерим", m.ContactName);
                Assert.Equal("wamid.TEXT1", m.ExternalId);
                Assert.Equal("Сколько стоит платье?", m.Text);
                Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764691200), m.SentAt);
            },
            m => Assert.Equal("[фото] вот это", m.Text),
            m => Assert.Equal("[голосовое сообщение]", m.Text));
    }

    [Fact]
    public void ParsesDeliveryStatuses()
    {
        var payload = WhatsAppWebhook.Parse(Statuses);

        Assert.Empty(payload.Messages);
        Assert.Collection(
            payload.Statuses,
            s => Assert.Equal(("wamid.OUT1", "delivered", (string?)null), (s.ExternalId, s.Status, s.Error)),
            s => Assert.Equal(("wamid.OUT2", "failed", "Re-engagement message"), (s.ExternalId, s.Status, s.Error)));
    }

    [Fact]
    public void UnknownShapesAreSkipped()
    {
        var payload = WhatsAppWebhook.Parse("""{ "entry": [{ "changes": [{ "value": { "messages": [{ "id": "x" }] } }] }] }""");

        Assert.Empty(payload.Messages);
        Assert.Empty(payload.Statuses);
    }

    [Fact]
    public void ReplyWindowIsOpenFor24Hours()
    {
        var last = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        Assert.True(ReplyWindow.IsOpen(last, last.AddHours(23).AddMinutes(59)));
        Assert.Equal(last.AddHours(24), ReplyWindow.ExpiresAt(last));
    }

    [Fact]
    public void ReplyWindowIsClosedAfter25HoursAndBeforeFirstMessage()
    {
        var last = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        // AC-14: клиент писал 25 часов назад — свободный текст отправить нельзя
        Assert.False(ReplyWindow.IsOpen(last, last.AddHours(25)));
        Assert.False(ReplyWindow.IsOpen(null, last));
    }

    [Fact]
    public void RefusalNeedsReason()
    {
        var validator = new UpdateLeadRequestValidator();

        Assert.False(validator.Validate(new UpdateLeadRequest(LeadStage.Refused, null, null, null, null, null)).IsValid);
        Assert.True(validator.Validate(new UpdateLeadRequest(LeadStage.Refused, null, null, null, "Дорого", null)).IsValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-100, false)]
    [InlineData(15000, true)]
    public void SaleNeedsPositiveAmount(long amount, bool valid)
    {
        Assert.Equal(valid, new MarkSaleRequestValidator().Validate(new MarkSaleRequest(amount, null)).IsValid);
    }

    [Theory]
    [InlineData("123456789012345", true)]
    [InlineData("+7 700 123 45 67", false)]
    [InlineData("", false)]
    public void PhoneNumberIdIsDigitsOnly(string value, bool valid)
    {
        Assert.Equal(valid, new ConnectWhatsAppRequestValidator().Validate(new ConnectWhatsAppRequest(value)).IsValid);
    }

    private static string Sign(byte[] body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(AppSecret), body));
}
