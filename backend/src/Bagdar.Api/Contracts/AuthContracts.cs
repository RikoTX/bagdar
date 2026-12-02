using Bagdar.Domain.Members;
using FluentValidation;

namespace Bagdar.Api.Contracts;

public sealed record LoginRequest(string Email, string Password);

/// <summary>Регистрация: новый бизнес и его владелец.</summary>
public sealed record RegisterRequest(string BusinessName, string Name, string Email, string Password);

/// <summary>Текущий пользователь, его бизнес и роль. MustChangePassword — пароль временный, интерфейс сначала просит его сменить.</summary>
public sealed record MeResponse(
    Guid UserId,
    string Name,
    string Email,
    Guid BusinessId,
    string BusinessName,
    BusinessRole Role,
    bool MustChangePassword);

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(256).WithName("Email");
        RuleFor(r => r.Password).NotEmpty().MaximumLength(256).WithName("Пароль");
    }
}

/// <summary>Правила пароля совпадают с настройками Identity в Program.cs (PasswordRules).</summary>
public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(r => r.BusinessName).NotEmpty().MaximumLength(200).WithName("Название бизнеса");
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Имя");
        RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(256).WithName("Email");
        RuleFor(r => r.Password).StrongPassword();
    }
}

/// <summary>Требования к паролю — техническая константа, общая для Identity и валидации.</summary>
public static class PasswordRules
{
    public const int MinLength = 8;

    /// <summary>Правила сильного пароля: длина, цифра, строчная и заглавная буква, спецсимвол.</summary>
    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule
            .NotEmpty().WithName("Пароль")
            .MinimumLength(MinLength).WithMessage($"Пароль должен быть не короче {MinLength} символов")
            .MaximumLength(256).WithName("Пароль")
            .Matches("[0-9]").WithMessage("Пароль должен содержать цифру")
            .Matches("[a-zа-яё]").WithMessage("Пароль должен содержать строчную букву")
            .Matches("[A-ZА-ЯЁ]").WithMessage("Пароль должен содержать заглавную букву")
            .Matches("[^a-zA-Zа-яА-ЯёЁ0-9]").WithMessage("Пароль должен содержать спецсимвол, например ! или -");
}
