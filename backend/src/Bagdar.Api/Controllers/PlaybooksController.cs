using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Playbooks;
using Bagdar.Domain.Playbooks;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Инструкции продаж и кризиса с версиями (API-PLAYBOOKS, таблица 3). Читают все роли (кризисный центр ссылается на пункты),
/// новую версию предлагают владелец и маркетолог, активирует только владелец.
/// </summary>
[Route("api/v1/playbooks")]
public sealed class PlaybooksController(PlaybooksService playbooks, IValidator<CreatePlaybookRequest> validator) : ModuleControllerBase
{
    /// <summary>Все версии вида, новые сверху, и заготовка для первой версии.</summary>
    [HttpGet]
    [ProducesResponseType<PlaybookListResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] PlaybookType type, CancellationToken cancellationToken) =>
        Ok(await playbooks.ListAsync(type, cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.ProposePlaybook)]
    [ProducesResponseType<PlaybookResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(CreatePlaybookRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return StatusCode(StatusCodes.Status201Created, await playbooks.CreateAsync(request, CurrentUserId, cancellationToken));
    }

    /// <summary>Утвердить версию: она начинает действовать, прежняя уходит в архив. Только владелец.</summary>
    [HttpPost("{id:guid}/activate")]
    [Authorize(Policy = Policies.ManagePlaybooks)]
    [ProducesResponseType<PlaybookResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ActivateAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await playbooks.ActivateAsync(id, CurrentUserId, cancellationToken));
}
