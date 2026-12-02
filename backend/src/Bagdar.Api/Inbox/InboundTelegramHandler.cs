using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Обработка события Telegram (CH-11.6): update из очереди webhook_events приводится к общему виду и сохраняется
/// через <see cref="InboundMessageStore"/>. Бизнес определяется по каналу, через который пришло событие.
/// </summary>
public sealed partial class InboundTelegramHandler(IServiceScopeFactory scopes, InboundMessageStore store, ILogger<InboundTelegramHandler> logger)
{
    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        if (TelegramUpdate.Unwrap(payload) is not var (accountId, message))
        {
            throw new FormatException("Событие Telegram без channelAccountId или update");
        }

        // Служебные update (правки, группы, сообщения ботов) не сохраняются
        if (message is null)
        {
            return;
        }

        ChannelAccount? account;
        await using (var scope = scopes.CreateAsyncScope())
        {
            account = await scope.ServiceProvider.GetRequiredService<BagdarDbContext>().ChannelAccounts.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(a => a.Id == accountId && a.Channel == Channel.Telegram, ct);
        }

        // Бота отключили, пока событие ждало обработки
        if (account is null)
        {
            LogUnknownAccount(logger, accountId);
            return;
        }

        await store.SaveAsync(
            new InboundMessage(
                account,
                message.UserId,
                message.Name,
                message.SharedPhone,
                message.Username,
                TelegramUpdate.ExternalId(account.ExternalId, message.ChatId, message.MessageId),
                message.SentAt,
                message.Text),
            ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram update for channel account {ChannelAccountId} that is no longer connected")]
    private static partial void LogUnknownAccount(ILogger logger, Guid channelAccountId);
}
