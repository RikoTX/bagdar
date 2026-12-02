using Bagdar.Domain.Members;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Человек в команде бизнеса.</summary>
public sealed record MemberResponse(
    Guid UserId,
    string Name,
    string Email,
    BusinessRole Role,
    bool MustChangePassword,
    bool IsCurrentUser,
    DateTimeOffset AddedAt);

/// <summary>Приглашение, которое ещё не принято.</summary>
public sealed record InvitationResponse(Guid Id, string Name, string Email, BusinessRole Role, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt);

public sealed record MembersResponse(IReadOnlyList<MemberResponse> Members, IReadOnlyList<InvitationResponse> Invitations);

/// <summary>Владелец создаёт аккаунт сам и задаёт временный пароль. При первом входе пароль нужно сменить.</summary>
public sealed record CreateMemberRequest(string Name, string Email, BusinessRole Role, string TemporaryPassword);

/// <summary>Приглашение по ссылке: человек сам задаёт пароль.</summary>
public sealed record InviteMemberRequest(string Name, string Email, BusinessRole Role);

/// <summary>Созданное приглашение. Token показывается один раз — в базе хранится только его хеш.</summary>
public sealed record CreatedInvitationResponse(InvitationResponse Invitation, string Token);

public sealed record ChangeMemberRoleRequest(BusinessRole Role);

/// <summary>Что видит человек, открывший ссылку приглашения.</summary>
public sealed record InvitationPreviewResponse(string BusinessName, string Name, string Email, BusinessRole Role, DateTimeOffset ExpiresAt);

public sealed record AcceptInvitationRequest(string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed class CreateMemberRequestValidator : AbstractValidator<CreateMemberRequest>
{
    public CreateMemberRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Имя");
        RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(256).WithName("Email");
        RuleFor(r => r.Role).IsInEnum().WithName("Роль");
        RuleFor(r => r.TemporaryPassword).StrongPassword();
    }
}

public sealed class InviteMemberRequestValidator : AbstractValidator<InviteMemberRequest>
{
    public InviteMemberRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Имя");
        RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(256).WithName("Email");
        RuleFor(r => r.Role).IsInEnum().WithName("Роль");
    }
}

public sealed class AcceptInvitationRequestValidator : AbstractValidator<AcceptInvitationRequest>
{
    public AcceptInvitationRequestValidator()
    {
        RuleFor(r => r.Password).StrongPassword();
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).NotEmpty().MaximumLength(256).WithName("Текущий пароль");
        RuleFor(r => r.NewPassword).StrongPassword()
            .NotEqual(r => r.CurrentPassword).WithMessage("Новый пароль должен отличаться от текущего");
    }
}
