using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Crisis;
using Bagdar.Api.Inbox;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Кризисный центр: инциденты, 10 шагов, черновики заявлений (6.13). Видят и ведут владелец, маркетолог и продавец;
/// уровень и заявления утверждает только владелец — это проверяет сервис, а утверждение заявления идёт через /actions.
/// </summary>
[Route("api/v1/incidents")]
[Authorize(Policy = Policies.OpenIncident)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class IncidentsController(
    CrisisService crisis,
    IValidator<CreateIncidentRequest> createValidator,
    IValidator<UpdateIncidentRequest> updateValidator,
    IValidator<UpdateIncidentStepRequest> stepValidator,
    IValidator<DraftStatementRequest> statementValidator) : ModuleControllerBase
{
    /// <summary>Журнал репутации (FR-1309).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<IncidentListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await crisis.ListAsync(cancellationToken));

    /// <summary>Справочник из ТЗ: 10 шагов, уровни, стратегии по типу вины, шаблоны заявлений.</summary>
    [HttpGet("guide")]
    [ProducesResponseType<CrisisGuideResponse>(StatusCodes.Status200OK)]
    public IActionResult Guide() => Ok(CrisisService.Guide());

    [HttpGet("{id:guid}")]
    [ProducesResponseType<IncidentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await crisis.GetAsync(id, cancellationToken));

    /// <summary>Открыть инцидент вручную (FR-1301).</summary>
    [HttpPost]
    [ProducesResponseType<IncidentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(CreateIncidentRequest request, CancellationToken cancellationToken)
    {
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await crisis.CreateAsync(request, Viewer(), cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Помощь агента: уровень и вина по фактам, подсказки к шагам, пострадавшие, репутация за 30 дней.</summary>
    [HttpGet("{id:guid}/assist")]
    [ProducesResponseType<IncidentAssistResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> AssistAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await crisis.AssistAsync(id, Viewer(), cancellationToken));

    /// <summary>Карточка: факты, тип вины, уровень (утверждает владелец), ответственный, утечка данных, статус.</summary>
    [HttpPatch("{id:guid}")]
    [ProducesResponseType<IncidentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateIncidentRequest request, CancellationToken cancellationToken)
    {
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await crisis.UpdateAsync(id, request, Viewer(), cancellationToken));
    }

    /// <summary>Шаг 1–10 (FR-1303): статус, ответственный, заметки.</summary>
    [HttpPatch("{id:guid}/steps/{step:int:range(1,10)}")]
    [ProducesResponseType<IncidentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateStepAsync(Guid id, int step, UpdateIncidentStepRequest request, CancellationToken cancellationToken)
    {
        var validation = await stepValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await crisis.UpdateStepAsync(id, step, request, Viewer(), cancellationToken));
    }

    /// <summary>
    /// Черновик заявления по шаблону (FR-1305): action_request crisis_statement в статусе proposed, ничего не отправляется.
    /// Утверждает владелец через POST /actions/{id}/approve.
    /// </summary>
    [HttpPost("{id:guid}/statements")]
    [ProducesResponseType<StatementResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DraftStatementAsync(Guid id, DraftStatementRequest request, CancellationToken cancellationToken)
    {
        var validation = await statementValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await crisis.DraftStatementAsync(id, request, Viewer(), cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    private InboxViewer Viewer() =>
        new(CurrentUserId, User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли"));
}

/// <summary>Инструкции продаж и кризиса с версиями (3, 7.6).</summary>
[Route("api/v1/playbooks")]
public sealed class PlaybooksController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-PLAYBOOKS");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-PLAYBOOKS");

    [HttpPost("{id:guid}/activate")]
    public IActionResult Activate(Guid id) => NotImplementedYet("API-PLAYBOOKS", "ROLE-02");
}
