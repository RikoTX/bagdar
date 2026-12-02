using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Inbox;

/// <summary>Кто смотрит «Входящие»: от роли зависит, какие диалоги видны (раздел 3).</summary>
public sealed record InboxViewer(Guid UserId, BusinessRole Role);

/// <summary>Фильтры списка диалогов (FR-207).</summary>
public sealed record ConversationFilter(Channel? Channel, LeadTemperature? Temperature, Guid? AssignedUserId, bool? AwaitingReply);

/// <summary>
/// «Входящие» (6.2): список диалогов, лента, ручной ответ, пауза агента, назначение продавца,
/// черновики агента на подтверждение (5.2). Продавец видит только назначенные ему и неназначенные диалоги.
/// </summary>
public sealed class InboxService(
    BagdarDbContext db,
    IEnumerable<IMessagingChannel> channels,
    InboxNotifier notifier,
    TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<ConversationResponse>> ListAsync(InboxViewer viewer, ConversationFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = Visible(viewer);
        if (filter.Channel is { } channel)
        {
            query = query.Where(c => c.Channel == channel);
        }

        if (filter.AssignedUserId is { } assigned)
        {
            query = query.Where(c => c.AssignedUserId == assigned);
        }

        if (filter.AwaitingReply is { } awaiting)
        {
            query = query.Where(c => c.AwaitingReply == awaiting);
        }

        if (filter.Temperature is { } temperature)
        {
            query = query.Where(c => db.Leads.Any(l => l.ConversationId == c.Id && l.Temperature == temperature));
        }

        var conversations = await query.AsNoTracking().OrderByDescending(c => c.LastMessageAt).Take(200).ToListAsync(ct);
        return await ToResponsesAsync(conversations, ct);
    }

    /// <summary>Лента диалога. Открытие помечает сообщения клиента прочитанными.</summary>
    public async Task<OperationResult<ConversationMessagesResponse>> MessagesAsync(Guid id, InboxViewer viewer, CancellationToken ct)
    {
        var conversation = await Visible(viewer).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return NotFound();
        }

        if (conversation.UnreadCount > 0)
        {
            conversation.UnreadCount = 0;
            await db.SaveChangesAsync(ct);
        }

        var messages = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id)
            .OrderBy(m => m.SentAt)
            .ThenBy(m => m.CreatedAt)
            .ToListAsync(ct);
        var authorIds = messages.Where(m => m.UserId is not null).Select(m => m.UserId!.Value).Distinct().ToList();
        var names = await UserNamesAsync(authorIds, ct);

        var response = (await ToResponsesAsync([conversation], ct))[0];
        return new ConversationMessagesResponse(
            response,
            messages.Select(m => new MessageResponse(
                m.Id, m.Author, m.UserId is { } u ? names.GetValueOrDefault(u) : null, m.Text, m.DeliveryStatus, m.DeliveryError, m.SentAt)).ToList());
    }

    /// <summary>
    /// Ручной ответ человека с номера бизнеса (FR-204, FR-403). Только в 24-часовом окне (FR-206).
    /// Неутверждённые черновики агента в этом диалоге отклоняются: человек ответил сам.
    /// </summary>
    public async Task<OperationResult<MessageResponse>> ReplyAsync(Guid id, string text, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var conversation = await Visible(viewer).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return NotFound();
        }

        var sent = await SendAsync(conversation, text.Trim(), MessageAuthor.Human, viewer, ct);
        if (sent.Error is { } error)
        {
            return error;
        }

        var drafts = await db.ActionRequests
            .Where(a => a.ConversationId == conversation.Id && a.Status == ActionStatus.Proposed)
            .ToListAsync(ct);
        var now = timeProvider.GetUtcNow();
        foreach (var draft in drafts)
        {
            draft.Status = ActionStatus.Rejected;
            draft.DecidedByUserId = viewer.UserId;
            draft.DecidedAt = now;
            draft.Error = "Человек ответил сам";
        }

        Audit("message.sent", "conversation", conversation.Id, viewer.UserId, null, new { channel = conversation.Channel, sent.Value!.ExternalId });
        await db.SaveChangesAsync(ct);
        await NotifyAsync(conversation, ct);

        var userName = (await UserNamesAsync([viewer.UserId], ct)).GetValueOrDefault(viewer.UserId);
        return ToResponse(sent.Value, userName);
    }

    /// <summary>Неутверждённые черновики агента (5.2): все видимые диалоги или один.</summary>
    public async Task<IReadOnlyList<ActionResponse>> DraftsAsync(Guid? conversationId, InboxViewer viewer, CancellationToken ct)
    {
        var visibleIds = Visible(viewer).Select(c => c.Id);
        var query = db.ActionRequests.AsNoTracking()
            .Where(a => a.Status == ActionStatus.Proposed && a.ConversationId != null && visibleIds.Contains(a.ConversationId.Value));
        if (conversationId is { } id)
        {
            query = query.Where(a => a.ConversationId == id);
        }

        return await query.OrderByDescending(a => a.CreatedAt)
            .Select(a => new ActionResponse(a.Id, a.Type, a.Status, a.ConversationId, a.DraftText, a.FinalText, a.Reason, a.CreatedAt))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Утвердить черновик агента (HR-5.2.1): человек может поправить текст. Сообщение уходит от имени агента
    /// с отметкой, кто утвердил; пара «черновик → итог» сохраняется.
    /// </summary>
    public async Task<OperationResult<ActionResponse>> ApproveDraftAsync(Guid actionId, string? editedText, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var action = await db.ActionRequests.SingleOrDefaultAsync(a => a.Id == actionId, ct);
        if (action is null || action.ConversationId is null)
        {
            return OperationError.NotFound("Черновик не найден");
        }

        var conversation = await Visible(viewer).SingleOrDefaultAsync(c => c.Id == action.ConversationId, ct);
        if (conversation is null)
        {
            return OperationError.NotFound("Черновик не найден");
        }

        if (action.Status != ActionStatus.Proposed)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Черновик уже утверждён или отклонён");
        }

        var finalText = string.IsNullOrWhiteSpace(editedText) ? action.DraftText : editedText.Trim();
        var now = timeProvider.GetUtcNow();
        action.FinalText = finalText;
        action.DecidedByUserId = viewer.UserId;
        action.DecidedAt = now;

        var sent = await SendAsync(conversation, finalText, MessageAuthor.Ai, viewer, ct);
        if (sent.Error is { } error)
        {
            // Утверждено, но канал не принял — фиксируем сбой, человек увидит причину
            action.Status = ActionStatus.Failed;
            action.Error = error.Title.Length > 1000 ? error.Title[..1000] : error.Title;
            await db.SaveChangesAsync(ct);
            return error;
        }

        action.Status = ActionStatus.Executed;
        action.ExecutedAt = now;
        Audit("action.approved", "action_request", action.Id, viewer.UserId, new { draft = action.DraftText }, new { final = finalText, edited = finalText != action.DraftText });
        await db.SaveChangesAsync(ct);
        await NotifyAsync(conversation, ct);
        return ToResponse(action);
    }

    public async Task<OperationResult<ActionResponse>> RejectDraftAsync(Guid actionId, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var action = await db.ActionRequests.SingleOrDefaultAsync(a => a.Id == actionId, ct);
        var conversation = action?.ConversationId is { } cid ? await Visible(viewer).SingleOrDefaultAsync(c => c.Id == cid, ct) : null;
        if (action is null || conversation is null)
        {
            return OperationError.NotFound("Черновик не найден");
        }

        if (action.Status != ActionStatus.Proposed)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Черновик уже утверждён или отклонён");
        }

        action.Status = ActionStatus.Rejected;
        action.DecidedByUserId = viewer.UserId;
        action.DecidedAt = timeProvider.GetUtcNow();
        Audit("action.rejected", "action_request", action.Id, viewer.UserId, new { draft = action.DraftText }, null);
        await db.SaveChangesAsync(ct);
        await notifier.ConversationUpdatedAsync(conversation.BusinessId, conversation.Id, ct);
        return ToResponse(action);
    }

    /// <summary>Пауза агента в диалоге (HR-5.2.4): дальше агент только предлагает черновики. Пишется в журнал.</summary>
    public async Task<OperationResult<ConversationResponse>> SetPausedAsync(Guid id, bool paused, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var conversation = await Visible(viewer).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return NotFound();
        }

        if (conversation.AgentPaused != paused)
        {
            conversation.AgentPaused = paused;
            Audit(paused ? "conversation.agent_paused" : "conversation.agent_resumed", "conversation", conversation.Id, viewer.UserId, null, null);
            await db.SaveChangesAsync(ct);
            await notifier.ConversationUpdatedAsync(conversation.BusinessId, conversation.Id, ct);
        }

        return (await ToResponsesAsync([conversation], ct))[0];
    }

    /// <summary>Назначить продавца. Продавец может взять только себе; владелец и маркетолог — любого из команды.</summary>
    public async Task<OperationResult<ConversationResponse>> AssignAsync(Guid id, Guid? userId, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var conversation = await Visible(viewer).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return NotFound();
        }

        if (viewer.Role == BusinessRole.Seller && userId is not null && userId != viewer.UserId)
        {
            return new OperationError(StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Продавец может взять диалог только себе");
        }

        if (userId is { } target && !await db.Memberships.AnyAsync(m => m.UserId == target, ct))
        {
            return OperationError.Invalid("userId", "Такого человека нет в команде");
        }

        if (conversation.AssignedUserId != userId)
        {
            conversation.AssignedUserId = userId;

            // Передан продавцу (FR-304)
            var lead = await LatestLeadAsync(conversation.Id, ct);
            if (userId is not null && lead is { Stage: LeadStage.New or LeadStage.InDialog })
            {
                lead.Stage = LeadStage.HandedOff;
                lead.SellerUserId = userId;
            }

            Audit("conversation.assigned", "conversation", conversation.Id, viewer.UserId, null, new { assignedUserId = userId });
            await db.SaveChangesAsync(ct);
            await notifier.ConversationUpdatedAsync(conversation.BusinessId, conversation.Id, ct);
            if (lead is not null)
            {
                await notifier.LeadUpdatedAsync(conversation.BusinessId, lead.Id, ct);
            }
        }

        return (await ToResponsesAsync([conversation], ct))[0];
    }

    /// <summary>
    /// Отправка сообщения клиенту в канал: окно ответа (у WhatsApp — 24 часа), ключи канала, подключённый номер или бот.
    /// Сохраняет сообщение и обновляет диалог и лид, но не сохраняет базу — это делает вызывающий метод.
    /// </summary>
    private async Task<OperationResult<Message>> SendAsync(Conversation conversation, string text, MessageAuthor author, InboxViewer viewer, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (!ReplyWindow.CanSendText(conversation.Channel, conversation.LastCustomerMessageAt, now))
        {
            return new OperationError(
                StatusCodes.Status400BadRequest,
                ProblemCodes.OutsideWindow,
                "Прошло больше 24 часов с последнего сообщения клиента. WhatsApp разрешает писать только одобренным шаблоном — они появятся позже");
        }

        var channel = channels.SingleOrDefault(c => c.Channel == conversation.Channel);
        if (channel is null || !channel.IsConfigured)
        {
            return new OperationError(StatusCodes.Status503ServiceUnavailable, ProblemCodes.ChannelNotConfigured, "Канал не настроен на сервере: нет ключей доступа");
        }

        var account = await db.ChannelAccounts.SingleOrDefaultAsync(a => a.Id == conversation.ChannelAccountId, ct);
        var customer = await db.Customers.SingleAsync(c => c.Id == conversation.CustomerId, ct);
        if (account is null || ReplyWindow.RecipientId(conversation.Channel, customer) is not { } recipientId)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.ChannelNotConnected, "Канал бизнеса отключён от Bagdar. Подключите его заново в Настройках");
        }

        var sent = await channel.SendTextAsync(account, recipientId, text, ct);
        if (!sent.Succeeded)
        {
            return new OperationError(StatusCodes.Status502BadGateway, ProblemCodes.ChannelSendFailed, $"{ChannelName(conversation.Channel)} не принял сообщение: {sent.Error}");
        }

        var message = new Message
        {
            ConversationId = conversation.Id,
            Author = author,
            UserId = viewer.UserId,
            Text = text,
            ExternalId = sent.ExternalId,
            DeliveryStatus = DeliveryStatus.Sent,
            SentAt = now,
        };
        db.Messages.Add(message);
        conversation.LastMessageAt = now;
        conversation.AwaitingReply = false;
        conversation.UnreadCount = 0;
        conversation.NeedsHuman = false;
        conversation.HandoffReason = null;

        // Продавец, который ответил в неназначенном диалоге, берёт его себе
        if (conversation.AssignedUserId is null && viewer.Role == BusinessRole.Seller)
        {
            conversation.AssignedUserId = viewer.UserId;
        }

        var lead = await LatestLeadAsync(conversation.Id, ct);
        if (lead is { Stage: LeadStage.New })
        {
            lead.Stage = LeadStage.InDialog;
        }

        return message;
    }

    private async Task NotifyAsync(Conversation conversation, CancellationToken ct)
    {
        await notifier.MessageCreatedAsync(conversation.BusinessId, conversation.Id, ct);
        if (await LatestLeadAsync(conversation.Id, ct) is { } lead)
        {
            await notifier.LeadUpdatedAsync(conversation.BusinessId, lead.Id, ct);
        }
    }

    private Task<Lead?> LatestLeadAsync(Guid conversationId, CancellationToken ct) =>
        db.Leads.Where(l => l.ConversationId == conversationId).OrderByDescending(l => l.CreatedAt).FirstOrDefaultAsync(ct);

    private IQueryable<Conversation> Visible(InboxViewer viewer) =>
        viewer.Role == BusinessRole.Seller
            ? db.Conversations.Where(c => c.AssignedUserId == null || c.AssignedUserId == viewer.UserId)
            : db.Conversations;

    private async Task<List<ConversationResponse>> ToResponsesAsync(List<Conversation> conversations, CancellationToken ct)
    {
        var ids = conversations.Select(c => c.Id).ToList();
        var customerIds = conversations.Select(c => c.CustomerId).Distinct().ToList();
        var customers = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var lastMessages = await db.Messages.AsNoTracking()
            .Where(m => ids.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.CreatedAt).First())
            .ToDictionaryAsync(m => m.ConversationId, ct);

        var leads = (await db.Leads.AsNoTracking().Where(l => ids.Contains(l.ConversationId)).ToListAsync(ct))
            .GroupBy(l => l.ConversationId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.CreatedAt).First());

        var drafts = await db.ActionRequests.AsNoTracking()
            .Where(a => a.Status == ActionStatus.Proposed && a.ConversationId != null && ids.Contains(a.ConversationId.Value))
            .Select(a => a.ConversationId!.Value)
            .Distinct()
            .ToListAsync(ct);

        var names = await UserNamesAsync(conversations.Where(c => c.AssignedUserId is not null).Select(c => c.AssignedUserId!.Value).Distinct().ToList(), ct);

        return conversations.Select(c =>
        {
            var customer = customers[c.CustomerId];
            var last = lastMessages.GetValueOrDefault(c.Id);
            var lead = leads.GetValueOrDefault(c.Id);
            return new ConversationResponse(
                c.Id,
                c.Channel,
                new CustomerResponse(customer.Id, customer.Name, customer.Phone),
                last is null ? null : new LastMessageResponse(last.Text, last.Author, last.SentAt),
                c.UnreadCount,
                c.AwaitingReply,
                c.AgentPaused,
                c.AssignedUserId,
                c.AssignedUserId is { } a ? names.GetValueOrDefault(a) : null,
                lead is null ? null : new LeadSummaryResponse(lead.Id, lead.Stage, lead.Temperature),
                ReplyWindow.ExpiresAt(c.Channel, c.LastCustomerMessageAt),
                c.LastMessageAt,
                c.NeedsHuman,
                c.HandoffReason,
                drafts.Contains(c.Id));
        }).ToList();
    }

    private async Task<Dictionary<Guid, string>> UserNamesAsync(List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);

    private void Audit(string action, string objectType, Guid objectId, Guid userId, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = objectType,
            ObjectId = objectId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
        });

    private static MessageResponse ToResponse(Message m, string? userName) =>
        new(m.Id, m.Author, userName, m.Text, m.DeliveryStatus, null, m.SentAt);

    private static ActionResponse ToResponse(ActionRequest a) =>
        new(a.Id, a.Type, a.Status, a.ConversationId, a.DraftText, a.FinalText, a.Reason, a.CreatedAt);

    private static OperationError NotFound() => OperationError.NotFound("Диалог не найден");

    private static string ChannelName(Channel channel) => channel switch
    {
        Channel.WhatsApp => "WhatsApp",
        Channel.Telegram => "Telegram",
        Channel.Instagram => "Instagram",
        _ => "Канал",
    };
}
