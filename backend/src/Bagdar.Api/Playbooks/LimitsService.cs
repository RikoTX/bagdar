using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Playbooks;

/// <summary>Состояние лимитов за месяц: достигнут ли и почему.</summary>
public sealed record LimitState(bool Reached, string? Reason, int AiRequests, int PaidMessages, DateOnly MonthStart);

/// <summary>
/// Лимиты расходов и параметры правил (NFR-12, 8.3.3). Считаются запросы к ИИ и платные сообщения (WhatsApp)
/// с первого числа месяца по поясу бизнеса. Лимит достигнут — агент сам не отвечает, диалоги идут людям,
/// владелец получает уведомление: запись в журнале и плашку на главной (один раз за месяц).
/// </summary>
public sealed class LimitsService(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<LimitsResponse> GetAsync(CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        var state = await StateAsync(business, ct);
        return ToResponse(business, state);
    }

    public async Task<LimitsResponse> UpdateAsync(UpdateLimitsRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var business = await db.Businesses.SingleAsync(ct);
        var before = Snapshot(business);
        business.AiRequestsLimitMonthly = request.AiRequestsLimitMonthly;
        business.PaidMessagesLimitMonthly = request.PaidMessagesLimitMonthly;
        business.MinSales = request.MinSales;
        business.StopCycles = request.StopCycles;
        business.ScaleCycles = request.ScaleCycles;

        // Лимит подняли или сняли — в этом месяце снова можно уведомить, если его опять достигнут
        business.LimitReachedNotifiedFor = null;
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "limits.changed",
            ObjectType = "business",
            ObjectId = business.Id,
            BeforeJson = JsonSerializer.Serialize(before, AuditJson),
            AfterJson = JsonSerializer.Serialize(Snapshot(business), AuditJson),
        });
        await db.SaveChangesAsync(ct);
        return ToResponse(business, await StateAsync(business, ct));
    }

    /// <summary>
    /// Проверка перед ответом агента. Если лимит достигнут впервые за месяц — пишет уведомление владельцу в журнал
    /// и запоминает месяц. Сохраняет вызывающий.
    /// </summary>
    public async Task<LimitState> CheckAsync(Business business, Channel channel, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(business);
        var state = await StateAsync(business, ct);

        // Платные сообщения ограничивают только платный канал: в Telegram агент может отвечать дальше
        var reached = state.AiRequests >= business.AiRequestsLimitMonthly
            || (channel == Channel.WhatsApp && state.PaidMessages >= business.PaidMessagesLimitMonthly);
        if (!reached)
        {
            return state with { Reached = false, Reason = null };
        }

        if (business.LimitReachedNotifiedFor != state.MonthStart)
        {
            business.LimitReachedNotifiedFor = state.MonthStart;
            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.Agent,
                Action = "limit.reached",
                ObjectType = "business",
                ObjectId = business.Id,
                AfterJson = JsonSerializer.Serialize(new { state.AiRequests, state.PaidMessages, Limits = Snapshot(business), state.Reason }, AuditJson),
            });
        }

        return state with { Reached = true };
    }

    private async Task<LimitState> StateAsync(Business business, CancellationToken ct)
    {
        var (monthStart, startAt) = MonthStart();
        var ai = await db.AiCalls.AsNoTracking().CountAsync(c => c.CreatedAt >= startAt, ct);
        var paid = await db.Messages.AsNoTracking()
            .Where(m => m.Author != MessageAuthor.Customer && m.SentAt >= startAt && m.DeliveryStatus != DeliveryStatus.Failed)
            .Join(db.Conversations.AsNoTracking().Where(c => c.Channel == Channel.WhatsApp), m => m.ConversationId, c => c.Id, (m, c) => m.Id)
            .CountAsync(ct);

        string? reason = null;
        if (business.AiRequestsLimitMonthly is { } aiLimit && ai >= aiLimit)
        {
            reason = $"Лимит запросов к ИИ на месяц исчерпан ({ai} из {aiLimit})";
        }
        else if (business.PaidMessagesLimitMonthly is { } messagesLimit && paid >= messagesLimit)
        {
            reason = $"Лимит платных сообщений на месяц исчерпан ({paid} из {messagesLimit})";
        }

        return new LimitState(reason is not null, reason, ai, paid, monthStart);
    }

    private (DateOnly MonthStart, DateTimeOffset StartAt) MonthStart()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var local = monthStart.ToDateTime(TimeOnly.MinValue);
        return (monthStart, new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime());
    }

    private static LimitsResponse ToResponse(Business b, LimitState s) =>
        new(b.AiRequestsLimitMonthly, b.PaidMessagesLimitMonthly, b.MinSales, b.StopCycles, b.ScaleCycles, s.MonthStart, s.AiRequests, s.PaidMessages, s.Reached);

    private static object Snapshot(Business b) =>
        new { b.AiRequestsLimitMonthly, b.PaidMessagesLimitMonthly, b.MinSales, b.StopCycles, b.ScaleCycles };
}
