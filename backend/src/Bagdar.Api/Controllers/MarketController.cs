using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Market;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Конкуренты: ручной ввод с источником и датой проверки (6.7). Экран видят владелец и маркетолог (раздел 12).
/// Выводы ИИ — через анализ competitors: POST /analyses с tool = competitors.
/// </summary>
[Route("api/v1/competitors")]
[Authorize(Policy = Policies.RunAnalysis)]
public sealed class CompetitorsController(MarketService market, IValidator<CompetitorRequest> validator) : ModuleControllerBase
{
    /// <summary>Таблица сравнения: строка «наш бизнес» первой, потом конкуренты.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CompetitorResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await market.ListCompetitorsAsync(cancellationToken));

    [HttpPost]
    [ProducesResponseType<CompetitorResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(CompetitorRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await market.CreateCompetitorAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Строка «наш бизнес»: создаётся при первом сохранении.</summary>
    [HttpPut("self")]
    [ProducesResponseType<CompetitorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SaveSelfAsync(CompetitorRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await market.SaveSelfAsync(request, CurrentUserId, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CompetitorResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, CompetitorRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await market.UpdateCompetitorAsync(id, request, CurrentUserId, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await market.DeleteCompetitorAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();
}

/// <summary>Партнёры и коллаборации (6.8): баллы, решение по правилу 8.3, черновик предложения от ИИ.</summary>
[Route("api/v1/partners")]
[Authorize(Policy = Policies.RunAnalysis)]
public sealed class PartnersController(
    MarketService market,
    IValidator<PartnerRequest> validator,
    IValidator<PartnerProposalRequest> proposalValidator) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PartnerResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await market.ListPartnersAsync(cancellationToken));

    [HttpPost]
    [ProducesResponseType<PartnerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(PartnerRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return StatusCode(StatusCodes.Status201Created, await market.CreatePartnerAsync(request, CurrentUserId, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<PartnerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, PartnerRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await market.UpdatePartnerAsync(id, request, CurrentUserId, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await market.DeletePartnerAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();

    /// <summary>ИИ предлагает оценку общей аудитории и пишет черновик предложения. Оценку специалиста не меняет.</summary>
    [HttpPost("{id:guid}/ai-draft")]
    [ProducesResponseType<PartnerAiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> AiDraftAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await market.DraftWithAiAsync(id, CurrentUserId, cancellationToken));

    /// <summary>Текст предложения от человека и статус: отправлено, принято, отказ.</summary>
    [HttpPut("{id:guid}/proposal")]
    [ProducesResponseType<PartnerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SaveProposalAsync(Guid id, PartnerProposalRequest request, CancellationToken cancellationToken)
    {
        var validation = await proposalValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await market.SaveProposalAsync(id, request, CurrentUserId, cancellationToken));
    }
}
