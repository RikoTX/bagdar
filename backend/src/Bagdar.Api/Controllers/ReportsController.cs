using Bagdar.Api.Auth;
using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Недельный отчёт и таблица CPA (6.12). Смотрят предприниматель, менеджер, маркетолог и таргетолог;
/// собрать отчёт и принять решение по публикации — те, кто запускает анализы.
/// </summary>
[Route("api/v1/reports")]
[Authorize(Policy = Policies.ViewReports)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ReportsController(ReportsService reports, IValidator<DecisionRequest> decisionValidator) : ModuleControllerBase
{
    /// <summary>Таблица CPA, посчитанная сейчас, и последние решения.</summary>
    [HttpGet("cpa")]
    [ProducesResponseType<CpaReportResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CpaAsync(CancellationToken cancellationToken) => Ok(await reports.CpaAsync(cancellationToken));

    /// <summary>Решение маркетолога по публикации.</summary>
    [HttpPost("decisions")]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<DecisionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DecideAsync(DecisionRequest request, CancellationToken cancellationToken)
    {
        var validation = await decisionValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await reports.DecideAsync(request, CurrentUserId, cancellationToken));
    }

    [HttpGet("weekly")]
    [ProducesResponseType<IReadOnlyList<WeeklyReportResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> WeeklyListAsync(CancellationToken cancellationToken) => Ok(await reports.WeeklyListAsync(cancellationToken));

    /// <summary>Собрать отчёт за 7 дней (FR-1201): на хакатоне — по кнопке.</summary>
    [HttpPost("weekly")]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<WeeklyReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BuildWeeklyAsync(WeeklyReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Respond(await reports.BuildWeeklyAsync(request.PeriodStart, CurrentUserId, cancellationToken));
    }
}
