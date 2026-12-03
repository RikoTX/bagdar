using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Domain.Leads;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Лиды и мини-CRM (6.3). Видят и меняют все роли; оплату отмечает только человек с суммой.</summary>
[Route("api/v1/leads")]
[Authorize(Policy = Policies.MarkSale)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class LeadsController(
    LeadsService leads,
    IValidator<UpdateLeadRequest> updateValidator,
    IValidator<MarkSaleRequest> saleValidator) : ModuleControllerBase
{
    /// <summary>Лиды, недавно изменённые сверху (FR-307). Поиск — по имени или телефону клиента.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LeadResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(
        [FromQuery] LeadStage? stage,
        [FromQuery] LeadTemperature? temperature,
        [FromQuery] Guid? sellerUserId,
        [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        Ok(await leads.ListAsync(new LeadFilter(stage, temperature, sellerUserId, search), cancellationToken));

    /// <summary>Публикации для выбора источника лида и ссылки на бота для их текста (FR-302).</summary>
    [HttpGet("sources")]
    [ProducesResponseType<IReadOnlyList<LeadSourceOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SourcesAsync(CancellationToken cancellationToken) =>
        Ok(await leads.SourceOptionsAsync(cancellationToken));

    /// <summary>Источник лида вручную (FR-302): публикация или null — «неизвестен».</summary>
    [HttpPut("{id:guid}/source")]
    [ProducesResponseType<LeadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> SetSourceAsync(Guid id, SetLeadSourceRequest request, CancellationToken cancellationToken) =>
        Respond(await leads.SetSourceAsync(id, request, CurrentUserId, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<LeadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await leads.GetAsync(id, cancellationToken));

    /// <summary>Правка лида: этап, статус, потребность, следующий шаг, продавец. Отказ без причины — 400 (FR-304).</summary>
    [HttpPatch("{id:guid}")]
    [ProducesResponseType<LeadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateLeadRequest request, CancellationToken cancellationToken)
    {
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await leads.UpdateAsync(id, request, CurrentUserId, cancellationToken));
    }

    /// <summary>Отметка оплаты или записи (FR-305): только человек, сумма обязательна.</summary>
    [HttpPost("{id:guid}/sales")]
    [ProducesResponseType<LeadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MarkSaleAsync(Guid id, MarkSaleRequest request, CancellationToken cancellationToken)
    {
        var validation = await saleValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await leads.MarkSaleAsync(id, request, CurrentUserId, cancellationToken));
    }
}
