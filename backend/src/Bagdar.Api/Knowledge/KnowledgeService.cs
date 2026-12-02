using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Knowledge;

/// <summary>
/// FAQ (FR-104) и акции (9.1, 7.4) — база знаний, из которой агент отвечает клиентам.
/// Читать могут все роли, менять — только владелец. Каждое изменение пишется в журнал.
/// </summary>
public sealed class KnowledgeService(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    // ---------- FAQ ----------

    public async Task<IReadOnlyList<FaqItemResponse>> ListFaqAsync(CancellationToken ct) =>
        await db.FaqItems.AsNoTracking()
            .OrderBy(f => f.CreatedAt)
            .Select(f => new FaqItemResponse(f.Id, f.Question, f.Answer, f.Language, f.UpdatedAt))
            .ToListAsync(ct);

    public async Task<FaqItemResponse> CreateFaqAsync(FaqItemRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = new FaqItem { Question = request.Question.Trim(), Answer = request.Answer.Trim(), Language = request.Language };
        db.FaqItems.Add(item);
        Audit("faq.created", "faq_item", item.Id, userId, null, FaqAudit(item));
        await db.SaveChangesAsync(ct);
        return ToResponse(item);
    }

    public async Task<OperationResult<FaqItemResponse>> UpdateFaqAsync(Guid id, FaqItemRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var item = await db.FaqItems.SingleOrDefaultAsync(f => f.Id == id, ct);
        if (item is null)
        {
            return FaqNotFound();
        }

        var before = FaqAudit(item);
        item.Question = request.Question.Trim();
        item.Answer = request.Answer.Trim();
        item.Language = request.Language;
        if (db.Entry(item).State == EntityState.Modified)
        {
            Audit("faq.updated", "faq_item", item.Id, userId, before, FaqAudit(item));
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(item);
    }

    public async Task<OperationError?> DeleteFaqAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var item = await db.FaqItems.SingleOrDefaultAsync(f => f.Id == id, ct);
        if (item is null)
        {
            return FaqNotFound();
        }

        db.FaqItems.Remove(item);
        Audit("faq.deleted", "faq_item", item.Id, userId, FaqAudit(item), null);
        await db.SaveChangesAsync(ct);
        return null;
    }

    // ---------- Акции ----------

    /// <summary>Сначала идущие, потом будущие, потом закончившиеся; внутри — по дате начала.</summary>
    public async Task<IReadOnlyList<PromotionResponse>> ListPromotionsAsync(CancellationToken ct)
    {
        var today = Today();
        var promotions = await db.Promotions.AsNoTracking().ToListAsync(ct);
        return promotions
            .Select(p => ToResponse(p, today))
            .OrderBy(p => p.Status)
            .ThenBy(p => p.StartsOn)
            .ThenBy(p => p.Title, StringComparer.CurrentCulture)
            .ToList();
    }

    public async Task<PromotionResponse> CreatePromotionAsync(PromotionRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var promotion = new Promotion
        {
            Title = request.Title.Trim(),
            Terms = request.Terms.Trim(),
            StartsOn = request.StartsOn,
            EndsOn = request.EndsOn,
        };
        db.Promotions.Add(promotion);
        Audit("promotion.created", "promotion", promotion.Id, userId, null, PromotionAudit(promotion));
        await db.SaveChangesAsync(ct);
        return ToResponse(promotion, Today());
    }

    public async Task<OperationResult<PromotionResponse>> UpdatePromotionAsync(Guid id, PromotionRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (promotion is null)
        {
            return PromotionNotFound();
        }

        var before = PromotionAudit(promotion);
        promotion.Title = request.Title.Trim();
        promotion.Terms = request.Terms.Trim();
        promotion.StartsOn = request.StartsOn;
        promotion.EndsOn = request.EndsOn;
        if (db.Entry(promotion).State == EntityState.Modified)
        {
            Audit("promotion.updated", "promotion", promotion.Id, userId, before, PromotionAudit(promotion));
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(promotion, Today());
    }

    public async Task<OperationError?> DeletePromotionAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var promotion = await db.Promotions.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (promotion is null)
        {
            return PromotionNotFound();
        }

        db.Promotions.Remove(promotion);
        Audit("promotion.deleted", "promotion", promotion.Id, userId, PromotionAudit(promotion), null);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Статус акции на дату: даты начала и окончания включительно.</summary>
    public static PromotionStatus StatusOn(DateOnly? startsOn, DateOnly? endsOn, DateOnly today) =>
        startsOn is { } start && start > today ? PromotionStatus.Scheduled
        : endsOn is { } end && end < today ? PromotionStatus.Ended
        : PromotionStatus.Active;

    private DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
    }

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

    private static object FaqAudit(FaqItem f) => new { f.Question, f.Answer, f.Language };

    private static object PromotionAudit(Promotion p) => new { p.Title, p.Terms, p.StartsOn, p.EndsOn };

    private static FaqItemResponse ToResponse(FaqItem f) => new(f.Id, f.Question, f.Answer, f.Language, f.UpdatedAt);

    private static PromotionResponse ToResponse(Promotion p, DateOnly today) =>
        new(p.Id, p.Title, p.Terms, p.StartsOn, p.EndsOn, StatusOn(p.StartsOn, p.EndsOn, today), p.UpdatedAt);

    private static OperationError FaqNotFound() => OperationError.NotFound("Вопрос не найден");

    private static OperationError PromotionNotFound() => OperationError.NotFound("Акция не найдена");
}
