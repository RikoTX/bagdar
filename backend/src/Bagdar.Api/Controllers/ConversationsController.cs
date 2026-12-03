using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Входящие (6.2): диалоги, лента, ручной ответ, пауза агента, назначение продавца.
/// Продавец видит назначенные ему и неназначенные диалоги, владелец и маркетолог — все.
/// </summary>
[Route("api/v1/conversations")]
[Authorize(Policy = Policies.ReplyToCustomer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ConversationsController(InboxService inbox, SellerHintsService hints, IValidator<ReplyRequest> replyValidator) : ModuleControllerBase
{
    /// <summary>Список диалогов, новые сверху (FR-201). Фильтры: канал, статус лида, продавец, «требует ответа» (FR-207).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ConversationResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(
        [FromQuery] Channel? channel,
        [FromQuery] LeadTemperature? temperature,
        [FromQuery] Guid? assignedUserId,
        [FromQuery] bool? awaitingReply,
        CancellationToken cancellationToken) =>
        Ok(await inbox.ListAsync(Viewer(), new ConversationFilter(channel, temperature, assignedUserId, awaitingReply), cancellationToken));

    /// <summary>Лента диалога (FR-202). Открытие помечает сообщения клиента прочитанными.</summary>
    [HttpGet("{id:guid}/messages")]
    [ProducesResponseType<ConversationMessagesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MessagesAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await inbox.MessagesAsync(id, Viewer(), cancellationToken));

    /// <summary>Ручной ответ с номера бизнеса (FR-204, FR-403). Вне 24-часового окна — 400 outside_24h_window (FR-206).</summary>
    [HttpPost("{id:guid}/messages")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ReplyAsync(Guid id, ReplyRequest request, CancellationToken cancellationToken)
    {
        var validation = await replyValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await inbox.ReplyAsync(id, request.Text, Viewer(), cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpPost("{id:guid}/pause")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> PauseAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await inbox.SetPausedAsync(id, true, Viewer(), cancellationToken));

    [HttpPost("{id:guid}/resume")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ResumeAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await inbox.SetPausedAsync(id, false, Viewer(), cancellationToken));

    /// <summary>Назначить продавца (userId) или снять назначение (null). Продавец может взять диалог только себе.</summary>
    [HttpPost("{id:guid}/assign")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> AssignAsync(Guid id, AssignConversationRequest request, CancellationToken cancellationToken) =>
        Respond(await inbox.AssignAsync(id, request.UserId, Viewer(), cancellationToken));

    /// <summary>
    /// Сводка и подсказки продавцу (FR-402, FR-404–FR-406): кто клиент, что хочет, что ответил агент, статус лида,
    /// следующий шаг; подсказка по ситуации, поля в скобках — только из базы.
    /// </summary>
    [HttpGet("{id:guid}/hints")]
    [ProducesResponseType<ConversationHintsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> HintsAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await hints.HintsAsync(id, Viewer(), cancellationToken));

    private InboxViewer Viewer() =>
        new(CurrentUserId, User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли"));
}
