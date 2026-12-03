using Bagdar.Api.Auth;
using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Расходы на публикации и кампании (6.12).</summary>
[Route("api/v1/expenses")]
[Authorize(Policy = Policies.ManageExpenses)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ExpensesController(ExpensesService expenses, IValidator<ExpenseRequest> validator) : ModuleControllerBase
{
    /// <summary>Расходы за период (даты включительно), новые сверху.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ExpenseResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        Ok(await expenses.ListAsync(from, to, cancellationToken));

    /// <summary>Публикации, на которые можно записать расход.</summary>
    [HttpGet("posts")]
    [ProducesResponseType<IReadOnlyList<ExpensePostOption>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PostsAsync(CancellationToken cancellationToken) =>
        Ok(await expenses.PostOptionsAsync(cancellationToken));

    /// <summary>Новый расход: на публикацию или на кампанию (FR-1203).</summary>
    [HttpPost]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(ExpenseRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await expenses.CreateAsync(request, CurrentUserId, cancellationToken));
    }

    /// <summary>Удалить ошибочный расход. В журнале остаётся запись с его данными.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await expenses.DeleteAsync(id, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : NoContent();
    }
}
