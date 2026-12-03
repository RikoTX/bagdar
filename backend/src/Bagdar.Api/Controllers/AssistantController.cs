using Bagdar.Api.Assistant;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Помощник: вопросы команды агенту (6.14). Доступен владельцу и маркетологу (раздел 3).</summary>
[Route("api/v1/assistant")]
public sealed class AssistantController(AssistantService assistant, IValidator<AssistantMessageRequest> validator) : ModuleControllerBase
{
    /// <summary>
    /// Ответ по данным бизнеса и готовым метрикам с кнопкой инструмента (FR-1401); посторонний вопрос — вежливый отказ (FR-1402).
    /// Если модель не подключена или ответ не прошёл проверку, причина в поле failure.
    /// </summary>
    [HttpPost("messages")]
    [Authorize(Policy = Policies.UseAssistant)]
    [ProducesResponseType<AssistantMessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> AskAsync(AssistantMessageRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Ok(await assistant.AskAsync(request, cancellationToken));
    }
}
