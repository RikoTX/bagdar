using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Вход, выход и текущий пользователь (раздел 3, 10).</summary>
[Route("api/v1/auth")]
public sealed class AuthController : ModuleControllerBase
{
    [HttpPost("login")]
    public IActionResult Login() => NotImplementedYet("API-AUTH", "ARCH-06");

    [HttpPost("logout")]
    public IActionResult Logout() => NotImplementedYet("API-AUTH", "ARCH-06");

    [HttpGet("/api/v1/me")]
    public IActionResult Me() => NotImplementedYet("API-AUTH", "ROLE-01");
}
