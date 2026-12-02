using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Controllers;

/// <summary>Вход, выход и текущий пользователь (раздел 3, 10). Сессия — cookie ASP.NET Core Identity.</summary>
[Route("api/v1/auth")]
public sealed class AuthController : ModuleControllerBase
{
    private readonly SignInManager<AppUser> _signInManager;
    private readonly UserManager<AppUser> _userManager;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly IValidator<RegisterRequest> _registerValidator;
    private readonly IValidator<ChangePasswordRequest> _changePasswordValidator;
    private readonly BagdarDbContext _db;

    public AuthController(
        SignInManager<AppUser> signInManager,
        UserManager<AppUser> userManager,
        IValidator<LoginRequest> loginValidator,
        IValidator<RegisterRequest> registerValidator,
        IValidator<ChangePasswordRequest> changePasswordValidator,
        BagdarDbContext db)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _loginValidator = loginValidator;
        _registerValidator = registerValidator;
        _changePasswordValidator = changePasswordValidator;
        _db = db;
    }

    /// <summary>
    /// Регистрация бизнеса: создаёт бизнес и пользователя с ролью владельца и сразу открывает сессию.
    /// Остальных людей добавляет владелец через /members (раздел 3).
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Register)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var validation = await _registerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var email = request.Email.Trim();
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return EmailTaken();
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var business = new Business { Name = request.BusinessName.Trim() };
        _db.Businesses.Add(business);
        await _db.SaveChangesAsync(cancellationToken);

        var user = new AppUser { Name = request.Name.Trim(), Email = email, UserName = email };
        var created = await _userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            // Транзакция откатится при выходе: бизнес без владельца не остаётся.
            if (created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
            {
                return EmailTaken();
            }

            var errors = new FluentValidation.Results.ValidationResult(
                created.Errors.Select(e => new FluentValidation.Results.ValidationFailure(nameof(RegisterRequest.Password), e.Description)));
            return ValidationFailed(errors);
        }

        _db.Memberships.Add(new Membership { BusinessId = business.Id, UserId = user.Id, Role = BusinessRole.Owner });
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await _signInManager.SignInAsync(user, isPersistent: false);

        return StatusCode(
            StatusCodes.Status201Created,
            new MeResponse(user.Id, user.Name, user.Email!, business.Id, business.Name, BusinessRole.Owner, false));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var validation = await _loginValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return InvalidCredentials();
        }

        var check = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            return InvalidCredentials();
        }

        var principal = await _signInManager.CreateUserPrincipalAsync(user);
        var businessId = principal.GetBusinessId();
        var role = principal.GetRole();
        if (businessId is null || role is null)
        {
            return CodedProblem(StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Пользователь не состоит ни в одном бизнесе");
        }

        await _signInManager.SignInAsync(user, isPersistent: false);

        var businessName = await _db.Businesses
            .IgnoreQueryFilters()
            .Where(b => b.Id == businessId)
            .Select(b => b.Name)
            .SingleAsync(cancellationToken);

        return Ok(new MeResponse(user.Id, user.Name, user.Email!, businessId.Value, businessName, role.Value, user.MustChangePassword));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAsync()
    {
        await _signInManager.SignOutAsync();
        return NoContent();
    }

    [HttpGet("/api/v1/me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MeAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var role = User.GetRole();
        var user = userId is null ? null : await _userManager.FindByIdAsync(userId.Value.ToString());

        // Бизнес читается через глобальный фильтр: виден только бизнес из сессии.
        var business = await _db.Businesses
            .AsNoTracking()
            .Select(b => new { b.Id, b.Name })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null || role is null || business is null)
        {
            return CodedProblem(StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated, "Сессия недействительна, войдите заново");
        }

        return Ok(new MeResponse(user.Id, user.Name, user.Email!, business.Id, business.Name, role.Value, user.MustChangePassword));
    }

    /// <summary>Смена пароля. Снимает отметку временного пароля и обновляет сессию.</summary>
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var validation = await _changePasswordValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var userId = User.GetUserId();
        var user = userId is null ? null : await _userManager.FindByIdAsync(userId.Value.ToString());
        if (user is null)
        {
            return CodedProblem(StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated, "Сессия недействительна, войдите заново");
        }

        var changed = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changed.Succeeded)
        {
            return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                ? CodedProblem(StatusCodes.Status400BadRequest, ProblemCodes.InvalidPassword, "Текущий пароль указан неверно")
                : ValidationFailed(new FluentValidation.Results.ValidationResult(
                    changed.Errors.Select(e => new FluentValidation.Results.ValidationFailure(nameof(ChangePasswordRequest.NewPassword), e.Description))));
        }

        user.MustChangePassword = false;
        await _userManager.UpdateAsync(user);

        // Смена пароля меняет метку безопасности: перевыпускаем cookie, чтобы текущая сессия осталась рабочей.
        await _signInManager.RefreshSignInAsync(user);
        return NoContent();
    }

    private ObjectResult EmailTaken() =>
        CodedProblem(StatusCodes.Status409Conflict, ProblemCodes.EmailTaken, "Пользователь с таким email уже зарегистрирован");

    private ObjectResult InvalidCredentials() =>
        CodedProblem(StatusCodes.Status401Unauthorized, ProblemCodes.InvalidCredentials, "Неверный email или пароль");
}
