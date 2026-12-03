using Bagdar.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Реалтайм для «Входящих» и мини-CRM (раздел 10): /hubs/inbox. Каждый пользователь слушает только свой бизнес.
/// События несут только идентификаторы — данные клиент перечитывает через API с проверкой прав.
/// </summary>
[Authorize]
public sealed class InboxHub : Hub
{
    public const string Path = "/hubs/inbox";

    public const string MessageCreated = "message.created";
    public const string ConversationUpdated = "conversation.updated";
    public const string LeadUpdated = "lead.updated";

    /// <summary>Агент передал диалог человеку — уведомление продавцу (FR-402).</summary>
    public const string HandedOff = "conversation.handed_off";

    /// <summary>Инцидент кризисного центра создан или изменён (в том числе предложен агентом по жалобе).</summary>
    public const string IncidentUpdated = "incident.updated";

    public static string GroupFor(Guid businessId) => $"business:{businessId}";

    public override async Task OnConnectedAsync()
    {
        var businessId = Context.User?.GetBusinessId() ?? throw new HubException("Нужно войти в систему");
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(businessId));
        await base.OnConnectedAsync();
    }
}

/// <summary>Оповещение открытых вкладок бизнеса об изменениях во «Входящих».</summary>
public sealed class InboxNotifier(IHubContext<InboxHub> hub)
{
    public Task MessageCreatedAsync(Guid businessId, Guid conversationId, CancellationToken ct) =>
        hub.Clients.Group(InboxHub.GroupFor(businessId)).SendAsync(InboxHub.MessageCreated, new { conversationId }, ct);

    public Task ConversationUpdatedAsync(Guid businessId, Guid conversationId, CancellationToken ct) =>
        hub.Clients.Group(InboxHub.GroupFor(businessId)).SendAsync(InboxHub.ConversationUpdated, new { conversationId }, ct);

    public Task HandedOffAsync(Guid businessId, Guid conversationId, CancellationToken ct) =>
        hub.Clients.Group(InboxHub.GroupFor(businessId)).SendAsync(InboxHub.HandedOff, new { conversationId }, ct);

    public Task IncidentUpdatedAsync(Guid businessId, Guid incidentId, CancellationToken ct) =>
        hub.Clients.Group(InboxHub.GroupFor(businessId)).SendAsync(InboxHub.IncidentUpdated, new { incidentId }, ct);

    public Task LeadUpdatedAsync(Guid businessId, Guid leadId, CancellationToken ct) =>
        hub.Clients.Group(InboxHub.GroupFor(businessId)).SendAsync(InboxHub.LeadUpdated, new { leadId }, ct);
}
