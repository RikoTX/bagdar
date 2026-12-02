using Microsoft.AspNetCore.Identity;

namespace Bagdar.Infrastructure.Identity;

/// <summary>Пользователь (таблица users, 9.1). Email, хеш пароля и блокировку ведёт ASP.NET Core Identity.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public required string Name { get; set; }

    /// <summary>Пароль временный (его задал владелец): при первом входе пользователь обязан его сменить.</summary>
    public bool MustChangePassword { get; set; }
}
