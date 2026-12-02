using Microsoft.AspNetCore.Identity;

namespace Bagdar.Infrastructure.Identity;

/// <summary>Пользователь (таблица users, 9.1). Email, хеш пароля и блокировку ведёт ASP.NET Core Identity.</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public required string Name { get; set; }
}
