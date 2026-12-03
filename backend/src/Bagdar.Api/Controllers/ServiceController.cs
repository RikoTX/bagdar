using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Controllers;

/// <summary>Журнал действий (только чтение, 13.3). Записи видны только своего бизнеса.</summary>
[Route("api/v1/audit-log")]
public sealed class AuditLogController : ModuleControllerBase
{
    private const int MaxPageSize = 100;

    private readonly BagdarDbContext _db;

    public AuditLogController(BagdarDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [Authorize(Policy = Policies.ViewAuditLog)]
    [ProducesResponseType<AuditLogPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ListAsync(
        [FromQuery] string? objectType,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            return CodedProblem(
                StatusCodes.Status400BadRequest,
                ProblemCodes.ValidationFailed,
                $"page должен быть от 1, pageSize — от 1 до {MaxPageSize}");
        }

        var query = _db.AuditLog.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(objectType))
        {
            query = query.Where(a => a.ObjectType == objectType);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogEntryResponse(
                a.Id,
                a.CreatedAt,
                a.ActorType,
                a.ActorUserId,
                _db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.Name).FirstOrDefault(),
                a.Action,
                a.ObjectType,
                a.ObjectId,
                a.AiProposalJson,
                a.BeforeJson,
                a.AfterJson))
            .ToListAsync(cancellationToken);

        return Ok(new AuditLogPageResponse(items, page, pageSize, total));
    }
}

/// <summary>Расходы на сообщения и запросы к ИИ (13.3).</summary>
[Route("api/v1/usage")]
public sealed class UsageController(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region) : ModuleControllerBase
{
    /// <summary>
    /// Запросы к ИИ и исходящие сообщения за период (даты включительно, по часовому поясу бизнеса).
    /// Без дат — текущий месяц.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewAuditLog)]
    [ProducesResponseType<UsageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetAsync([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var start = from ?? new DateOnly(today.Year, today.Month, 1);
        var end = to ?? today;
        if (end < start)
        {
            return CodedProblem(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, "Дата «по» раньше даты «с»");
        }

        var startAt = StartOf(start, zone);
        var endAt = StartOf(end.AddDays(1), zone);

        var ai = await db.AiCalls.AsNoTracking()
            .Where(c => c.CreatedAt >= startAt && c.CreatedAt < endAt)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Rejected = g.Count(c => !c.Passed),
                Input = g.Sum(c => (long)c.InputTokens),
                Output = g.Sum(c => (long)c.OutputTokens),
            })
            .SingleOrDefaultAsync(cancellationToken);

        var outgoing = db.Messages.AsNoTracking()
            .Where(m => m.Author != MessageAuthor.Customer && m.SentAt >= startAt && m.SentAt < endAt);
        var sent = await outgoing.CountAsync(m => m.DeliveryStatus != DeliveryStatus.Failed, cancellationToken);
        var failed = await outgoing.CountAsync(m => m.DeliveryStatus == DeliveryStatus.Failed, cancellationToken);

        return Ok(new UsageResponse(start, end, ai?.Count ?? 0, ai?.Rejected ?? 0, ai?.Input ?? 0, ai?.Output ?? 0, sent, failed));
    }

    private static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
