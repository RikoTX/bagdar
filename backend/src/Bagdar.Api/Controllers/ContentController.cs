using Bagdar.Api.Auth;
using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Контент-план и карточки публикаций (6.11). Экран видят владелец и маркетолог, они же утверждают (раздел 3).
/// Метрики публикации — часть недельного отчёта (6.12) и пока не реализованы.
/// </summary>
[Route("api/v1/posts")]
[Authorize(Policy = Policies.ApproveContent)]
public sealed class PostsController(
    ContentService content,
    IValidator<PostRequest> validator,
    IValidator<PublishedRequest> publishedValidator,
    IValidator<GeneratePlanRequest> planValidator) : ModuleControllerBase
{
    /// <summary>Самый длинный период списка: две недели плана и запас.</summary>
    private const int MaxListDays = 62;

    /// <summary>Карточки с датой публикации от from до to включительно.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PostResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListAsync([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        if (from is not { } start || to is not { } end || end < start || end.DayNumber - start.DayNumber > MaxListDays)
        {
            return Problem(OperationError.Invalid("period", $"Укажите from и to: период до {MaxListDays} дней"));
        }

        return Ok(await content.ListAsync(start, end, cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType<PostResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(PostRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await content.CreateAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Правка карточки; у утверждённой утверждение снимается.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<PostResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, PostRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await content.UpdateAsync(id, request, CurrentUserId, cancellationToken));
    }

    /// <summary>Удалить неутверждённую карточку, например идею ИИ, которая не подошла.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await content.DeleteAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();

    /// <summary>План на неделю от ИИ по подтверждённому анализу (FR-1101, FR-1103).</summary>
    [HttpPost("generate-plan")]
    [ProducesResponseType<GeneratePlanResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> GeneratePlanAsync(GeneratePlanRequest request, CancellationToken cancellationToken)
    {
        var validation = await planValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await content.GeneratePlanAsync(request, CurrentUserId, cancellationToken));
    }

    /// <summary>Текст или сценарий от ИИ для карточки (FR-1103).</summary>
    [HttpPost("{id:guid}/ai-draft")]
    [ProducesResponseType<PostAiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AiDraftAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await content.AiDraftAsync(id, CurrentUserId, cancellationToken));

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<PostResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ApproveAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await content.ApproveAsync(id, CurrentUserId, cancellationToken));

    /// <summary>Человек опубликовал вручную и вставил ссылку (FR-1104).</summary>
    [HttpPost("{id:guid}/published")]
    [ProducesResponseType<PostResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> PublishedAsync(Guid id, PublishedRequest request, CancellationToken cancellationToken)
    {
        var validation = await publishedValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await content.PublishedAsync(id, request, CurrentUserId, cancellationToken));
    }

    [HttpPost("{id:guid}/metrics")]
    public IActionResult Metrics(Guid id) => NotImplementedYet("API-CONTENT", "FR-1202");
}

/// <summary>Расходы на публикации и кампании (6.12).</summary>
[Route("api/v1/expenses")]
public sealed class ExpensesController : ModuleControllerBase
{
    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-CONTENT", "FR-1203");
}

/// <summary>Недельный отчёт и таблица CPA (6.12).</summary>
[Route("api/v1/reports")]
public sealed class ReportsController : ModuleControllerBase
{
    [HttpPost("weekly")]
    public IActionResult Weekly() => NotImplementedYet("API-REPORTS", "FR-1201", "FR-1202");

    [HttpGet("cpa")]
    public IActionResult Cpa() => NotImplementedYet("API-REPORTS", "FR-1203", "FR-1204", "FR-1205");
}
