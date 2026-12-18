using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Members;
using Bagdar.Infrastructure.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bagdar.Api.Controllers;

/// <summary>
/// Команда бизнеса (раздел 3): только владелец добавляет, меняет роль и удаляет людей.
/// Менеджер видит список команды без приглашений — чтобы смотреть диалоги по продавцам.
/// </summary>
[Route("api/v1/members")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class MembersController(
    MembersService members,
    IValidator<CreateMemberRequest> createValidator,
    IValidator<InviteMemberRequest> inviteValidator) : ModuleControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.ViewTeam)]
    [ProducesResponseType<MembersResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken)
    {
        var list = await members.ListAsync(CurrentUserId, cancellationToken);
        return Ok(Policies.Allows(Policies.ManageChannelsUsersLimits, User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли"))
            ? list
            : list with { Invitations = [] });
    }

    /// <summary>Создать аккаунт с временным паролем. При первом входе пароль нужно сменить.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<MemberResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(CreateMemberRequest request, CancellationToken cancellationToken)
    {
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await members.CreateAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Создать ссылку-приглашение. Токен в ответе показывается один раз.</summary>
    [HttpPost("invitations")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<CreatedInvitationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> InviteAsync(InviteMemberRequest request, CancellationToken cancellationToken)
    {
        var validation = await inviteValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await members.InviteAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpDelete("invitations/{id:guid}")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RevokeInvitationAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await members.RevokeInvitationAsync(id, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : NoContent();
    }

    [HttpPatch("{userId:guid}")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<MemberResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ChangeRoleAsync(Guid userId, ChangeMemberRoleRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Role))
        {
            return Problem(OperationError.Invalid("role", "Неизвестная роль"));
        }

        var result = await members.ChangeRoleAsync(userId, request.Role, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : Ok(result.Value);
    }

    [HttpDelete("{userId:guid}")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RemoveAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await members.RemoveAsync(userId, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : NoContent();
    }
}

/// <summary>Страница приглашения: доступна без входа, по токену из ссылки.</summary>
[Route("api/v1/invitations")]
[AllowAnonymous]
public sealed class InvitationsController(
    MembersService members,
    SignInManager<AppUser> signInManager,
    IValidator<AcceptInvitationRequest> acceptValidator) : ModuleControllerBase
{
    [HttpGet("{token}")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<InvitationPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> PreviewAsync(string token, CancellationToken cancellationToken)
    {
        var result = await members.PreviewAsync(token, cancellationToken);
        return result.Error is { } error ? Problem(error) : Ok(result.Value);
    }

    /// <summary>Принять приглашение: задать пароль и сразу войти.</summary>
    [HttpPost("{token}/accept")]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> AcceptAsync(string token, AcceptInvitationRequest request, CancellationToken cancellationToken)
    {
        var validation = await acceptValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await members.AcceptAsync(token, request.Password, cancellationToken);
        if (result.Error is { } error)
        {
            return Problem(error);
        }

        var accepted = result.Value!;
        await signInManager.SignInAsync(accepted.User, isPersistent: false);
        return StatusCode(StatusCodes.Status201Created, new MeResponse(
            accepted.User.Id, accepted.User.Name, accepted.User.Email!, accepted.BusinessId, accepted.BusinessName, accepted.Role, false));
    }
}
