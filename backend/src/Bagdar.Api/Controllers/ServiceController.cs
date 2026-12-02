using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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
    public async Task<IActionResult> ListAsync([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            return CodedProblem(
                StatusCodes.Status400BadRequest,
                ProblemCodes.ValidationFailed,
                $"page должен быть от 1, pageSize — от 1 до {MaxPageSize}");
        }

        var query = _db.AuditLog.AsNoTracking();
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
public sealed class UsageController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult Get() => NotImplementedYet("API-SERVICE", "NFR-12");
}
