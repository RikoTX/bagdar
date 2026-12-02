using Bagdar.Api.Auth;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels.WhatsApp;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Обработка события вебхука WhatsApp (FR-205, FR-301): сообщения клиентов и статусы доставки.
/// Бизнес определяется по подключённому номеру (phone_number_id), дальше сообщение идёт общим путём <see cref="InboundMessageStore"/>.
/// </summary>
public sealed partial class InboundWhatsAppHandler(IServiceScopeFactory scopes, InboundMessageStore store, ILogger<InboundWhatsAppHandler> logger)
{
    private static readonly Dictionary<string, DeliveryStatus> StatusMap = new(StringComparer.Ordinal)
    {
        ["sent"] = DeliveryStatus.Sent,
        ["delivered"] = DeliveryStatus.Delivered,
        ["read"] = DeliveryStatus.Read,
        ["failed"] = DeliveryStatus.Failed,
    };

    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        var parsed = WhatsAppWebhook.Parse(payload);
        foreach (var message in parsed.Messages)
        {
            await HandleMessageAsync(message, ct);
        }

        foreach (var status in parsed.Statuses)
        {
            await HandleStatusAsync(status, ct);
        }
    }

    private async Task HandleMessageAsync(WhatsAppInboundMessage inbound, CancellationToken ct)
    {
        ChannelAccount? account;
        await using (var scope = scopes.CreateAsyncScope())
        {
            account = await scope.ServiceProvider.GetRequiredService<BagdarDbContext>().ChannelAccounts.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(a => a.Channel == Channel.WhatsApp && a.ExternalId == inbound.PhoneNumberId, ct);
        }

        // Номер ещё не привязан к бизнесу — сообщение некому показать
        if (account is null)
        {
            LogUnknownNumber(logger, inbound.PhoneNumberId);
            return;
        }

        await store.SaveAsync(
            new InboundMessage(account, inbound.WaId, inbound.ContactName, "+" + inbound.WaId, null, inbound.ExternalId, inbound.SentAt, inbound.Text),
            ct);
    }

    private async Task HandleStatusAsync(WhatsAppStatusUpdate update, CancellationToken ct)
    {
        if (!StatusMap.TryGetValue(update.Status, out var status))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();
        var message = await db.Messages.IgnoreQueryFilters().SingleOrDefaultAsync(m => m.ExternalId == update.ExternalId, ct);
        if (message is null)
        {
            return;
        }

        scope.ServiceProvider.GetRequiredService<HttpBusinessContext>().UseBusiness(message.BusinessId);

        // Статусы приходят не по порядку: «доставлено» после «прочитано» не откатывает статус назад
        if (status == DeliveryStatus.Failed || status > message.DeliveryStatus)
        {
            message.DeliveryStatus = status;
            message.DeliveryError = status == DeliveryStatus.Failed ? update.Error ?? "Сообщение не доставлено" : null;
            await db.SaveChangesAsync(ct);
            await scope.ServiceProvider.GetRequiredService<InboxNotifier>()
                .MessageCreatedAsync(message.BusinessId, message.ConversationId, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp message for phone number {PhoneNumberId} that is not connected to any business")]
    private static partial void LogUnknownNumber(ILogger logger, string phoneNumberId);
}
