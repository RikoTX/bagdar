using Bagdar.Api.Analyses;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Calc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Загрузка таблиц продаж: файл, сопоставление столбцов, правка строк (6.5).</summary>
[Route("api/v1/datasets")]
public sealed class DatasetsController : ModuleControllerBase
{
    [HttpPost]
    public IActionResult Upload() => NotImplementedYet("API-ANALYSIS", "FR-501");

    [HttpPut("{id:guid}/mapping")]
    public IActionResult Mapping(Guid id) => NotImplementedYet("API-ANALYSIS", "FR-502");

    [HttpPatch("{id:guid}/rows")]
    public IActionResult Rows(Guid id) => NotImplementedYet("API-ANALYSIS", "FR-503", "FR-504");
}

/// <summary>Инструменты анализа и проверка результатов человеком (5, 6.5–6.10).</summary>
[Route("api/v1/analyses")]
public sealed class AnalysesController(AnalysisService analyses) : ModuleControllerBase
{
    /// <summary>Запустить инструмент. Результат создаётся черновиком (draft).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> RunAsync(RunAnalysisRequest request, CancellationToken cancellationToken)
    {
        var result = await analyses.RunAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await analyses.GetAsync(id, cancellationToken));

    /// <summary>Расчёт конкретной цифры: формула, входы с источниками, предупреждения.</summary>
    [HttpGet("{id:guid}/explain/{metricId}")]
    [ProducesResponseType<Metric>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ExplainAsync(Guid id, string metricId, CancellationToken cancellationToken) =>
        Respond(await analyses.ExplainAsync(id, metricId, cancellationToken));

    [HttpPost("{id:guid}/submit-review")]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SubmitReviewAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await analyses.SubmitForReviewAsync(id, CurrentUserId, cancellationToken));

    [HttpPost("{id:guid}/request-changes")]
    [Authorize(Policy = Policies.ApproveAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RequestChangesAsync(Guid id, RequestChangesRequest request, CancellationToken cancellationToken) =>
        Respond(await analyses.RequestChangesAsync(id, request.Comment, CurrentUserId, cancellationToken));

    /// <summary>Подтвердить версию: владелец или маркетолог, все пять пунктов чек-листа, версия актуальна.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = Policies.ApproveAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ApproveAsync(Guid id, ApproveAnalysisRequest request, CancellationToken cancellationToken)
    {
        var role = User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли");
        return Respond(await analyses.ApproveAsync(id, request, CurrentUserId, role, cancellationToken));
    }

    /// <summary>Скачать подтверждённый результат. draft, in_review, needs_fix — 403 not_approved; данные изменились — 403 approval_stale.</summary>
    [HttpGet("{id:guid}/export")]
    [Authorize(Policy = Policies.DownloadAnalysis)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, AnalysisExcelExporter.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ExportAsync(Guid id, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var result = await analyses.ExportAsync(id, format, CurrentUserId, cancellationToken);
        return result.Error is { } error
            ? Problem(error)
            : File(result.Value!.Content, result.Value.ContentType, result.Value.FileName);
    }

    private Guid CurrentUserId => User.GetUserId() ?? throw new InvalidOperationException("В сессии нет пользователя");

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Error is { } error ? Problem(error) : Ok(result.Value);
}

/// <summary>Всё, что ждёт проверки: анализы и действия (5).</summary>
[Route("api/v1/review-queue")]
public sealed class ReviewQueueController(AnalysisService analyses) : ModuleControllerBase
{
    /// <summary>Анализы на проверке. Действия появятся вместе с очередью подтверждения (5.2).</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ApproveAnalysis)]
    [ProducesResponseType<IReadOnlyList<ReviewQueueItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await analyses.ReviewQueueAsync(cancellationToken));
}

/// <summary>Очередь подтверждения исходящих действий (5.2).</summary>
[Route("api/v1/actions")]
public sealed class ActionsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-ACTIONS", "HR-5.2.1");

    [HttpPost("{id:guid}/approve")]
    public IActionResult Approve(Guid id) => NotImplementedYet("API-ACTIONS", "HR-5.2.1", "HR-5.2.2");

    [HttpPost("{id:guid}/reject")]
    public IActionResult Reject(Guid id) => NotImplementedYet("API-ACTIONS", "HR-5.2.1");
}
