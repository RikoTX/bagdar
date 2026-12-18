using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Leads;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Home;

/// <summary>
/// Сводка главной (SCR-02): неотвеченные диалоги, горячие лиды, что ждёт проверки, инциденты, расход за месяц.
/// Своя для каждой профессии (ROLE-06): блок есть, только если у роли есть права на его раздел, иначе null.
/// Продавец видит только свои и свободные диалоги и лиды (как во «Входящих»).
/// </summary>
public sealed class HomeService(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region, Playbooks.LimitsService limits)
{
    private const int ListSize = 5;

    private static readonly LeadStage[] ClosedStages = [LeadStage.Paid, LeadStage.RepeatSale, LeadStage.Refused];

    public async Task<HomeResponse> GetAsync(InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var seller = viewer.Role == BusinessRole.Seller;
        var seesInbox = Policies.Allows(Policies.ReplyToCustomer, viewer.Role);
        var seesLeads = Policies.Allows(Policies.MarkSale, viewer.Role);
        var visible = InboxVisibility.Visible(db.Conversations.AsNoTracking(), viewer);

        // Сначала переданные агентом, потом те, где клиент ждёт дольше всех
        var waiting = visible.Where(c => c.NeedsHuman || c.AwaitingReply);
        int? attentionTotal = seesInbox ? await waiting.CountAsync(ct) : null;
        var attention = seesInbox
            ? await waiting
                .OrderByDescending(c => c.NeedsHuman)
                .ThenBy(c => c.LastCustomerMessageAt ?? c.LastMessageAt)
                .Take(ListSize)
                .ToListAsync(ct)
            : [];

        var hot = db.Leads.AsNoTracking()
            .Where(l => l.Temperature == LeadTemperature.Hot && !ClosedStages.Contains(l.Stage));
        if (seller)
        {
            hot = hot.Where(l => l.SellerUserId == null || l.SellerUserId == viewer.UserId);
        }

        int? hotTotal = seesLeads ? await hot.CountAsync(ct) : null;
        var hotLeads = seesLeads ? await hot.OrderByDescending(l => l.UpdatedAt).Take(ListSize).ToListAsync(ct) : [];

        var visibleIds = visible.Select(c => c.Id);
        int? drafts = seesInbox
            ? await db.ActionRequests.AsNoTracking()
                .CountAsync(a => a.Status == ActionStatus.Proposed && a.ConversationId != null && visibleIds.Contains(a.ConversationId.Value), ct)
            : null;

        var incidents = await db.Incidents.AsNoTracking()
            .Where(i => i.Status == IncidentStatus.Proposed || i.Status == IncidentStatus.Open)
            .OrderByDescending(i => i.CreatedAt)
            .Take(ListSize)
            .Select(i => new HomeIncident(i.Id, i.Title, i.Status, i.Level, i.SuggestedLevel, i.CreatedAt))
            .ToListAsync(ct);

        int? inReview = Policies.Allows(Policies.ApproveAnalysis, viewer.Role)
            ? await db.AnalysisResults.AsNoTracking().CountAsync(a => a.Status == AnalysisStatus.InReview, ct)
            : null;
        var spend = Policies.Allows(Policies.ManageExpenses, viewer.Role) ? await SpendAsync(ct) : null;

        // Уведомление владельцу (NFR-12): лимит исчерпан — агент не отвечает сам, диалоги идут людям
        string? limitWarning = null;
        if (viewer.Role == BusinessRole.Owner)
        {
            var state = await limits.GetAsync(ct);
            limitWarning = state.LimitReached
                ? "Лимит расходов на месяц исчерпан: агент не отвечает клиентам сам, диалоги передаются людям. Поднять лимит — в Настройках"
                : null;
        }

        var customerIds = attention.Select(c => c.CustomerId).Concat(hotLeads.Select(l => l.CustomerId)).Distinct().ToList();
        var customers = await db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name ?? c.Phone ?? "Клиент", ct);
        var attentionIds = attention.Select(c => c.Id).ToList();
        var lastCustomerMessages = await db.Messages.AsNoTracking()
            .Where(m => attentionIds.Contains(m.ConversationId) && m.Author == MessageAuthor.Customer)
            .GroupBy(m => m.ConversationId)
            .Select(g => g.OrderByDescending(m => m.SentAt).Select(m => new { m.ConversationId, m.Text }).First())
            .ToDictionaryAsync(m => m.ConversationId, m => m.Text, ct);

        return new HomeResponse(
            attention.Select(c => new HomeConversation(
                c.Id,
                customers.GetValueOrDefault(c.CustomerId, "Клиент"),
                c.Channel,
                c.NeedsHuman,
                c.HandoffReason,
                lastCustomerMessages.GetValueOrDefault(c.Id),
                c.NeedsHuman && c.HandedOffAt is { } handedOff ? handedOff : c.LastCustomerMessageAt ?? c.LastMessageAt)).ToList(),
            attentionTotal,
            hotLeads.Select(l => new HomeLead(
                l.Id,
                l.ConversationId,
                customers.GetValueOrDefault(l.CustomerId, "Клиент"),
                l.Need,
                l.Stage,
                l.Amount,
                l.NextStep,
                l.UpdatedAt)).ToList(),
            hotTotal,
            drafts,
            inReview,
            incidents,
            spend,
            limitWarning);
    }

    private async Task<HomeSpend> SpendAsync(CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var local = monthStart.ToDateTime(TimeOnly.MinValue);
        var startAt = new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();

        var expenses = await db.Expenses.AsNoTracking().Where(e => e.SpentOn >= monthStart).SumAsync(e => (long?)e.Amount, ct) ?? 0;
        var ai = await db.AiCalls.AsNoTracking().CountAsync(c => c.CreatedAt >= startAt, ct);
        var sent = await db.Messages.AsNoTracking()
            .CountAsync(m => m.Author != MessageAuthor.Customer && m.SentAt >= startAt && m.DeliveryStatus != DeliveryStatus.Failed, ct);
        return new HomeSpend(monthStart, expenses, ai, sent);
    }
}
