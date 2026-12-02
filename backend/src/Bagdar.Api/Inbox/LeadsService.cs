using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Inbox;

/// <summary>Фильтр мини-CRM (FR-307): этап, статус, продавец и поиск по имени или телефону.</summary>
public sealed record LeadFilter(LeadStage? Stage, LeadTemperature? Temperature, Guid? SellerUserId, string? Search);

/// <summary>
/// Мини-CRM (6.3): лиды, этапы, отметка оплаты. «Оплачено» ставит только человек и только с суммой (FR-305),
/// отказ — только с причиной (FR-304). Каждое изменение пишется в журнал.
/// </summary>
public sealed class LeadsService(BagdarDbContext db, InboxNotifier notifier, TimeProvider timeProvider, IOptions<RegionOptions> region)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<LeadResponse>> ListAsync(LeadFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = db.Leads.AsNoTracking();
        if (filter.Stage is { } stage)
        {
            query = query.Where(l => l.Stage == stage);
        }

        if (filter.Temperature is { } temperature)
        {
            query = query.Where(l => l.Temperature == temperature);
        }

        if (filter.SellerUserId is { } seller)
        {
            query = query.Where(l => l.SellerUserId == seller);
        }

        if (filter.Search is { Length: > 0 } search)
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(l => db.Customers.Any(c => c.Id == l.CustomerId
                && (EF.Functions.ILike(c.Name ?? string.Empty, pattern) || EF.Functions.ILike(c.Phone ?? string.Empty, pattern))));
        }

        var leads = await query.OrderByDescending(l => l.UpdatedAt).Take(500).ToListAsync(ct);
        return await ToResponsesAsync(leads, ct);
    }

    public async Task<OperationResult<LeadResponse>> GetAsync(Guid id, CancellationToken ct)
    {
        var lead = await db.Leads.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id, ct);
        return lead is null ? NotFound() : (await ToResponsesAsync([lead], ct))[0];
    }

    public async Task<OperationResult<LeadResponse>> UpdateAsync(Guid id, UpdateLeadRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var lead = await db.Leads.SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return NotFound();
        }

        var paidStages = new[] { LeadStage.Paid, LeadStage.RepeatSale };
        if (paidStages.Contains(request.Stage) && !paidStages.Contains(lead.Stage))
        {
            return OperationError.Invalid("stage", "«Оплачено» ставится отметкой оплаты с суммой");
        }

        if (request.SellerUserId is { } seller && !await db.Memberships.AnyAsync(m => m.UserId == seller, ct))
        {
            return OperationError.Invalid("sellerUserId", "Такого человека нет в команде");
        }

        var before = Snapshot(lead);
        lead.Stage = request.Stage;
        lead.Temperature = request.Temperature;
        lead.Need = Clean(request.Need);
        lead.NextStep = Clean(request.NextStep);
        lead.RefusalReason = request.Stage == LeadStage.Refused ? Clean(request.RefusalReason) : null;
        lead.SellerUserId = request.SellerUserId;

        if (db.Entry(lead).State == EntityState.Modified)
        {
            Audit("lead.updated", lead.Id, userId, before, Snapshot(lead));
            await db.SaveChangesAsync(ct);
            await notifier.LeadUpdatedAsync(lead.BusinessId, lead.Id, ct);
        }

        return (await ToResponsesAsync([lead], ct))[0];
    }

    /// <summary>
    /// Отметка оплаты или записи (FR-305). Первая оплата — этап «Оплачено», следующие — «Повторная продажа».
    /// Пересчёт CPA публикации появится вместе с публикациями (FR-1204).
    /// </summary>
    public async Task<OperationResult<LeadResponse>> MarkSaleAsync(Guid id, MarkSaleRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var lead = await db.Leads.SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lead is null)
        {
            return NotFound();
        }

        var sale = new Sale
        {
            LeadId = lead.Id,
            Amount = request.Amount,
            SoldOn = request.SoldOn ?? Today(),
            MarkedByUserId = userId,
        };
        db.Sales.Add(sale);

        var before = Snapshot(lead);
        lead.Stage = lead.Stage is LeadStage.Paid or LeadStage.RepeatSale ? LeadStage.RepeatSale : LeadStage.Paid;
        lead.Amount += request.Amount;
        lead.RefusalReason = null;

        Audit("lead.sale_marked", lead.Id, userId, before, new { sale.Amount, sale.SoldOn, lead.Stage, total = lead.Amount });
        await db.SaveChangesAsync(ct);
        await notifier.LeadUpdatedAsync(lead.BusinessId, lead.Id, ct);
        return (await ToResponsesAsync([lead], ct))[0];
    }

    private async Task<List<LeadResponse>> ToResponsesAsync(List<Lead> leads, CancellationToken ct)
    {
        var customerIds = leads.Select(l => l.CustomerId).Distinct().ToList();
        var customers = await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var conversationIds = leads.Select(l => l.ConversationId).Distinct().ToList();
        var channels = await db.Conversations.AsNoTracking().Where(c => conversationIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Channel, ct);
        var sellerIds = leads.Where(l => l.SellerUserId is not null).Select(l => l.SellerUserId!.Value).Distinct().ToList();
        var names = sellerIds.Count == 0
            ? []
            : await db.Users.AsNoTracking().Where(u => sellerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        return leads.Select(l =>
        {
            var customer = customers[l.CustomerId];
            return new LeadResponse(
                l.Id,
                new CustomerResponse(customer.Id, customer.Name, customer.Phone),
                l.ConversationId,
                channels[l.ConversationId],
                l.PromoCode,
                l.Need,
                l.Temperature,
                l.TemperatureReason,
                l.Stage,
                l.Amount,
                l.SellerUserId,
                l.SellerUserId is { } s ? names.GetValueOrDefault(s) : null,
                l.NextStep,
                l.RefusalReason,
                l.CreatedAt,
                l.UpdatedAt);
        }).ToList();
    }

    private DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
    }

    private static object Snapshot(Lead l) => new { l.Stage, l.Temperature, l.Need, l.NextStep, l.RefusalReason, l.SellerUserId, l.Amount };

    private void Audit(string action, Guid leadId, Guid userId, object before, object after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = "lead",
            ObjectId = leadId,
            BeforeJson = JsonSerializer.Serialize(before, AuditJson),
            AfterJson = JsonSerializer.Serialize(after, AuditJson),
        });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OperationError NotFound() => OperationError.NotFound("Лид не найден");
}
