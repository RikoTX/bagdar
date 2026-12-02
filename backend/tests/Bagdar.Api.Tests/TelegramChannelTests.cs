using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Channels.Telegram;
using Microsoft.AspNetCore.DataProtection;

namespace Bagdar.Api.Tests;

/// <summary>Telegram (CH-11.6, CH-11.10): разбор update, формат события очереди, окно ответа, токен бота.</summary>
public class TelegramChannelTests
{
    private const string TextUpdate = """
        {
          "update_id": 900001,
          "message": {
            "message_id": 17,
            "from": { "id": 5550001, "is_bot": false, "first_name": "Айгерим", "last_name": "Сапарова", "username": "aigerim_s", "language_code": "ru" },
            "chat": { "id": 5550001, "type": "private", "first_name": "Айгерим" },
            "date": 1764691200,
            "text": "Сколько стоит платье?"
          }
        }
        """;

    [Fact]
    public void ParsesPrivateTextMessage()
    {
        var message = Parse(TextUpdate);

        Assert.NotNull(message);
        Assert.Equal(900001, message.UpdateId);
        Assert.Equal("5550001", message.ChatId);
        Assert.Equal("5550001", message.UserId);
        Assert.Equal("Айгерим Сапарова", message.Name);
        Assert.Equal("aigerim_s", message.Username);
        Assert.Equal("17", message.MessageId);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764691200), message.SentAt);
        Assert.Equal("Сколько стоит платье?", message.Text);
        Assert.Null(message.SharedPhone);
    }

    [Theory]
    [InlineData("""{ "photo": [{ "file_id": "a" }], "caption": "вот это" }""", "[фото] вот это")]
    [InlineData("""{ "voice": { "file_id": "a" } }""", "[голосовое сообщение]")]
    [InlineData("""{ "sticker": { "file_id": "a", "emoji": "👍" } }""", "[стикер 👍]")]
    [InlineData("""{ "sticker": { "file_id": "a" } }""", "[стикер]")]
    [InlineData("""{ "document": { "file_id": "a" } }""", "[документ]")]
    [InlineData("""{ "location": { "latitude": 43.2, "longitude": 76.9 } }""", "[геолокация]")]
    public void MediaBecomesLabel(string content, string expected)
    {
        var message = Parse(Update(content));

        Assert.Equal(expected, message?.Text);
    }

    [Fact]
    public void OwnSharedContactGivesPhone()
    {
        var own = Parse(Update("""{ "contact": { "phone_number": "+7 701 111 22 33", "first_name": "Айгерим", "user_id": 5550001 } }"""));
        var someoneElse = Parse(Update("""{ "contact": { "phone_number": "+77019998877", "first_name": "Друг", "user_id": 42 } }"""));

        Assert.Equal("+77011112233", own?.SharedPhone);
        Assert.Equal("[контакт]", own?.Text);
        Assert.Null(someoneElse?.SharedPhone);
    }

    [Theory]
    [InlineData("""{ "update_id": 1, "message": { "message_id": 1, "from": { "id": 1, "is_bot": false }, "chat": { "id": -100, "type": "group" }, "date": 1, "text": "hi" } }""")]
    [InlineData("""{ "update_id": 1, "message": { "message_id": 1, "from": { "id": 1, "is_bot": true }, "chat": { "id": 1, "type": "private" }, "date": 1, "text": "hi" } }""")]
    [InlineData("""{ "update_id": 1, "edited_message": { "message_id": 1, "from": { "id": 1, "is_bot": false }, "chat": { "id": 1, "type": "private" }, "date": 1, "text": "hi" } }""")]
    [InlineData("""{ "update_id": 1, "my_chat_member": {} }""")]
    [InlineData("""{ "message": { "message_id": 1 } }""")]
    public void NonCustomerUpdatesAreSkipped(string json)
    {
        Assert.Null(Parse(json));
    }

    [Fact]
    public void QueueEventKeepsAccountAndUpdate()
    {
        var accountId = Guid.NewGuid();
        using var update = JsonDocument.Parse(TextUpdate);

        var unwrapped = TelegramUpdate.Unwrap(TelegramUpdate.Wrap(accountId, update.RootElement));

        Assert.NotNull(unwrapped);
        Assert.Equal(accountId, unwrapped.Value.ChannelAccountId);
        Assert.Equal("Сколько стоит платье?", unwrapped.Value.Message?.Text);
        Assert.Null(TelegramUpdate.Unwrap("""{ "update": {} }"""));
    }

    [Fact]
    public void MessageIdIsUniqueAcrossBotsAndChats()
    {
        // id сообщения в Telegram повторяется в разных чатах и у разных ботов — в Bagdar он уникален по всем каналам (AC-16)
        Assert.NotEqual(TelegramUpdate.ExternalId("111", "5550001", "17"), TelegramUpdate.ExternalId("222", "5550001", "17"));
        Assert.NotEqual(TelegramUpdate.ExternalId("111", "5550001", "17"), TelegramUpdate.ExternalId("111", "5550002", "17"));
    }

    [Fact]
    public void TelegramHasNoReplyWindow()
    {
        var last = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        Assert.True(ReplyWindow.CanSendText(Channel.Telegram, last, last.AddDays(10)));
        Assert.False(ReplyWindow.CanSendText(Channel.Telegram, null, last));
        Assert.Null(ReplyWindow.ExpiresAt(Channel.Telegram, last));
        Assert.False(ReplyWindow.CanSendText(Channel.WhatsApp, last, last.AddHours(25)));
        Assert.Equal(last.AddHours(24), ReplyWindow.ExpiresAt(Channel.WhatsApp, last));
    }

    [Fact]
    public void RecipientDependsOnChannel()
    {
        var customer = new Customer { WhatsAppId = "77011112233", TelegramId = "5550001" };

        Assert.Equal("77011112233", ReplyWindow.RecipientId(Channel.WhatsApp, customer));
        Assert.Equal("5550001", ReplyWindow.RecipientId(Channel.Telegram, customer));
        Assert.Null(ReplyWindow.RecipientId(Channel.Telegram, new Customer { WhatsAppId = "77011112233" }));
    }

    [Theory]
    [InlineData("1234567890:AAH3kZq_bc-defGhIJklMNopQRstuVWxyz12", true)]
    [InlineData("  1234567890:AAH3kZq_bc-defGhIJklMNopQRstuVWxyz12  ", true)]
    [InlineData("AAH3kZq_bc-defGhIJklMNopQRstuVWxyz12", false)]
    [InlineData("1234567890:short", false)]
    [InlineData("", false)]
    public void BotTokenFormatIsChecked(string token, bool valid)
    {
        Assert.Equal(valid, new ConnectTelegramRequestValidator().Validate(new ConnectTelegramRequest(token)).IsValid);
    }

    [Fact]
    public void TokenIsStoredEncrypted()
    {
        var secrets = new ChannelSecrets(new EphemeralDataProtectionProvider());
        const string token = "1234567890:AAH3kZq_bc-defGhIJklMNopQRstuVWxyz12";

        var encrypted = secrets.Protect(token);

        Assert.DoesNotContain("AAH3kZq", encrypted, StringComparison.Ordinal);
        Assert.Equal(token, secrets.Unprotect(encrypted));
        Assert.Null(secrets.Unprotect("повреждённая запись"));
        Assert.Null(secrets.Unprotect(null));
    }

    [Fact]
    public void WebhookSecretIsRandomAndOnlyHashIsKept()
    {
        var first = ChannelSecrets.NewWebhookSecret();
        var second = ChannelSecrets.NewWebhookSecret();

        Assert.NotEqual(first, second);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", first);
        Assert.Equal(64, ChannelSecrets.Hash(first).Length);
        Assert.Equal(ChannelSecrets.Hash(first), ChannelSecrets.Hash(first));
    }

    private static string Update(string content) =>
        "{ \"update_id\": 900002, \"message\": { \"message_id\": 18, \"from\": { \"id\": 5550001, \"is_bot\": false, \"first_name\": \"Айгерим\" }, "
        + "\"chat\": { \"id\": 5550001, \"type\": \"private\" }, \"date\": 1764691260, "
        + content.Trim()[1..^1] + " } }";

    private static TelegramInboundMessage? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return TelegramUpdate.Parse(doc.RootElement);
    }
}
