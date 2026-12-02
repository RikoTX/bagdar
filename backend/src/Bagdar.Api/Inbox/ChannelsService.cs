using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Channels.WhatsApp;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Подключение каналов бизнеса (раздел 11). Менять может только владелец.
/// WhatsApp подключается по Phone number ID: сервер проверяет номер в Meta токеном приложения Bagdar.
/// Telegram — по токену бота из @BotFather: сервер проверяет его в Telegram и хранит только зашифрованным.
/// </summary>
public sealed class ChannelsService(
    BagdarDbContext db,
    WhatsAppChannel whatsApp,
    TelegramChannel telegram,
    TelegramWebhooks telegramWebhooks,
    ChannelSecrets secrets)
{
    public const string WhatsAppWebhookPath = "/api/v1/webhooks/whatsapp";

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<ChannelsResponse> ListAsync(CancellationToken ct)
    {
        var accounts = await db.ChannelAccounts.AsNoTracking().OrderBy(a => a.CreatedAt).ToListAsync(ct);
        return new ChannelsResponse(
            whatsApp.IsConfigured,
            WhatsAppWebhookPath,
            telegramWebhooks.Enabled ? TelegramReceiveMode.Webhook : TelegramReceiveMode.Polling,
            accounts.Select(ToResponse).ToList());
    }

    public async Task<OperationResult<ChannelAccountResponse>> ConnectWhatsAppAsync(string phoneNumberId, Guid userId, CancellationToken ct)
    {
        if (!whatsApp.IsConfigured)
        {
            return new OperationError(
                StatusCodes.Status503ServiceUnavailable,
                ProblemCodes.ChannelNotConfigured,
                "На сервере не заданы ключи WhatsApp: WhatsApp__AccessToken, WhatsApp__AppSecret, WhatsApp__VerifyToken в .env");
        }

        var id = phoneNumberId.Trim();
        if (await IsTakenAsync(Channel.WhatsApp, id, ct))
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.ChannelTaken, "Этот номер уже подключён к Bagdar");
        }

        var (info, error) = await whatsApp.GetPhoneNumberAsync(id, ct);
        if (info is null)
        {
            return OperationError.Invalid("phoneNumberId", $"Meta не нашла номер с таким Phone number ID или у токена нет к нему доступа: {error}");
        }

        var account = new ChannelAccount
        {
            Channel = Channel.WhatsApp,
            ExternalId = id,
            DisplayName = info.DisplayPhoneNumber,
            VerifiedName = info.VerifiedName,
        };
        return await AddAsync(account, userId, ct);
    }

    /// <summary>
    /// Подключить бота Telegram (CH-11.6): getMe проверяет токен, затем включается приём сообщений —
    /// вебхук, если у сервера есть публичный адрес, иначе опрос. Токен шифруется и наружу не отдаётся (CH-11.10).
    /// </summary>
    public async Task<OperationResult<ChannelAccountResponse>> ConnectTelegramAsync(string botToken, Guid userId, CancellationToken ct)
    {
        var token = botToken.Trim();
        var (bot, error) = await telegram.GetMeAsync(token, ct);
        if (bot is null)
        {
            return OperationError.Invalid("botToken", error ?? "Telegram не принял токен");
        }

        if (await IsTakenAsync(Channel.Telegram, bot.Id, ct))
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.ChannelTaken, $"Бот @{bot.Username} уже подключён к Bagdar");
        }

        var account = new ChannelAccount
        {
            Channel = Channel.Telegram,
            ExternalId = bot.Id,
            DisplayName = "@" + bot.Username,
            VerifiedName = bot.FirstName,
            EncryptedToken = secrets.Protect(token),
        };

        // Без публичного адреса сообщения забирает опрос (TelegramReceiver): старый вебхук бота ему мешает
        var receiveError = telegramWebhooks.Enabled
            ? await telegramWebhooks.RegisterAsync(account, token, ct)
            : await telegram.DeleteWebhookAsync(token, ct);
        if (receiveError is not null)
        {
            return new OperationError(
                StatusCodes.Status502BadGateway,
                ProblemCodes.ChannelSendFailed,
                $"Бот найден, но Telegram не включил приём сообщений: {receiveError}");
        }

        return await AddAsync(account, userId, ct);
    }

    /// <summary>Отключить канал. Переписка остаётся, но ответить в ней нельзя, пока канал не подключат снова.</summary>
    public async Task<OperationError?> DisconnectAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var account = await db.ChannelAccounts.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (account is null)
        {
            return OperationError.NotFound("Канал не найден");
        }

        // Вебхук бота выключается, чтобы Telegram не слал сообщения на сервер, который их уже не примет
        if (account.Channel == Channel.Telegram && telegramWebhooks.Enabled && secrets.Unprotect(account.EncryptedToken) is { } token)
        {
            await telegram.DeleteWebhookAsync(token, ct);
        }

        db.ChannelAccounts.Remove(account);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "channel.disconnected",
            ObjectType = "channel_account",
            ObjectId = account.Id,
            BeforeJson = JsonSerializer.Serialize(new { channel = account.Channel, account.ExternalId, account.DisplayName }, AuditJson),
        });
        await db.SaveChangesAsync(ct);
        return null;
    }

    private Task<bool> IsTakenAsync(Channel channel, string externalId, CancellationToken ct) =>
        db.ChannelAccounts.IgnoreQueryFilters().AnyAsync(a => a.Channel == channel && a.ExternalId == externalId, ct);

    private async Task<OperationResult<ChannelAccountResponse>> AddAsync(ChannelAccount account, Guid userId, CancellationToken ct)
    {
        db.ChannelAccounts.Add(account);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "channel.connected",
            ObjectType = "channel_account",
            ObjectId = account.Id,
            AfterJson = JsonSerializer.Serialize(new { channel = account.Channel, account.ExternalId, account.DisplayName }, AuditJson),
        });
        await db.SaveChangesAsync(ct);
        return ToResponse(account);
    }

    private static ChannelAccountResponse ToResponse(ChannelAccount a) =>
        new(a.Id, a.Channel, a.ExternalId, a.DisplayName, a.VerifiedName, a.CreatedAt);
}
