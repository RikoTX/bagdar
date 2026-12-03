using Bagdar.Agent.SellerHints;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Сводка и подсказки продавцу (6.4): кто клиент, что хочет, что ответил агент, статус лида, следующий шаг (FR-402);
/// подсказка по ситуации с полями только из базы (FR-404–FR-406). Ситуацию по сообщению клиента определяет агент,
/// «молчит» — сервер по времени.
/// </summary>
public sealed class SellerHintsService(BagdarDbContext db, TimeProvider timeProvider, IOptions<HintsOptions> options)
{
    private const int MessagesToScan = 100;

    public async Task<OperationResult<ConversationHintsResponse>> HintsAsync(Guid id, InboxViewer viewer, CancellationToken ct)
    {
        var conversation = await InboxVisibility.Visible(db.Conversations, viewer).AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null)
        {
            return OperationError.NotFound("Диалог не найден");
        }

        var customer = await db.Customers.AsNoTracking().SingleAsync(c => c.Id == conversation.CustomerId, ct);
        var lead = await db.Leads.AsNoTracking().Where(l => l.ConversationId == id).OrderByDescending(l => l.CreatedAt).FirstOrDefaultAsync(ct);
        var messages = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id)
            .OrderByDescending(m => m.SentAt).ThenByDescending(m => m.CreatedAt)
            .Take(MessagesToScan)
            .ToListAsync(ct);
        messages.Reverse();

        var settings = options.Value;
        var agentAnswers = messages.Where(m => m.Author == MessageAuthor.Ai).TakeLast(settings.AgentAnswersInSummary).Select(m => m.Text).ToList();

        var lastCustomer = messages.FindLastIndex(m => m.Author == MessageAuthor.Customer);
        var afterCustomer = messages.Skip(lastCustomer + 1).ToList();
        var lastWordIsCustomer = messages.Count > 0 && messages[^1].Author == MessageAuthor.Customer;
        var now = timeProvider.GetUtcNow();

        var product = conversation.SituationProductId is { } productId
            ? await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == productId, ct)
            : null;
        var facts = new HintFacts(product is null ? null : product.Variant is { } v ? $"{product.Name}, {v}" : product.Name, product?.Price);

        SalesSituation? current = null;
        if (lastWordIsCustomer && conversation.Situation is { } situation)
        {
            current = situation;
        }
        else if (SalesHints.IsSilent(
            afterCustomer.LastOrDefault()?.SentAt,
            afterCustomer.Count,
            lastWordIsBusiness: messages.Count > 0 && !lastWordIsCustomer && lastCustomer >= 0,
            windowOpen: ReplyWindow.CanSendText(conversation.Channel, conversation.LastCustomerMessageAt, now),
            now,
            TimeSpan.FromHours(settings.SilentAfterHours)))
        {
            current = SalesSituation.Silent;
        }

        var all = SalesHints.Situations.Select(s => ToResponse(SalesHints.Build(s, facts))).ToList();
        var currentHint = current is { } c ? all.Single(h => h.Situation == c) : null;

        var nextStep = lead?.NextStep
            ?? (conversation.NeedsHuman && conversation.HandoffKind is { } kind ? SalesHints.NextStep(kind) : currentHint?.Advice);

        var summary = new HandoffSummaryResponse(
            new CustomerResponse(customer.Id, customer.Name, customer.Phone),
            conversation.Channel,
            lead?.Need,
            lead?.Temperature,
            lead?.TemperatureReason,
            lead?.Stage,
            agentAnswers,
            conversation.NeedsHuman,
            conversation.HandoffKind,
            conversation.HandoffReason,
            conversation.HandedOffAt,
            nextStep);

        // Действующая инструкция продаж — продавец видит пункты рядом с подсказками (get_sales_playbook, 7.2)
        var playbook = await db.Playbooks.AsNoTracking()
            .Where(p => p.Type == Domain.Playbooks.PlaybookType.Sales && p.Status == Domain.Playbooks.PlaybookStatus.Active)
            .Select(p => new PlaybookItemsResponse(p.Version, p.Items))
            .SingleOrDefaultAsync(ct);

        return new ConversationHintsResponse(summary, currentHint, all, playbook);
    }

    private static SituationHintResponse ToResponse(SituationHint hint) =>
        new(
            hint.Situation,
            hint.Title,
            hint.Advice,
            [.. hint.Phrases.Select(p => new HintPhraseResponse(p.Template, p.Text, [.. p.Fields.Select(f => new HintFieldResponse(f.Name, f.Value))]))]);
}

/// <summary>Какие диалоги видит пользователь (раздел 3): продавец — назначенные ему и неназначенные, остальные — все.</summary>
public static class InboxVisibility
{
    public static IQueryable<Conversation> Visible(IQueryable<Conversation> conversations, InboxViewer viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return viewer.Role == Domain.Members.BusinessRole.Seller
            ? conversations.Where(c => c.AssignedUserId == null || c.AssignedUserId == viewer.UserId)
            : conversations;
    }
}
