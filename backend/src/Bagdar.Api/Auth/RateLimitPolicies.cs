namespace Bagdar.Api.Auth;

/// <summary>Ограничение частоты запросов (NFR-10). Значения — только из конфигурации RateLimiting:{политика}.</summary>
public static class RateLimitPolicies
{
    public const string SectionName = "RateLimiting";

    public const string Login = "Login";

    public const string Register = "Register";

    /// <summary>Вебхуки каналов (NFR-10). Лимит общий для всех адресов Meta, поэтому заметно выше, чем у входа.</summary>
    public const string Webhook = "Webhook";

    public static readonly IReadOnlyList<string> All = [Login, Register, Webhook];
}

/// <summary>Окно ограничения: сколько запросов с одного IP за сколько секунд.</summary>
public sealed class FixedWindowLimitOptions
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }
}
