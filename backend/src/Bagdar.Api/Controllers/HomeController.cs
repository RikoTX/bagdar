using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Home;
using Bagdar.Api.Inbox;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Главная (SCR-02): видят все роли, состав зависит от роли.</summary>
[Route("api/v1/home")]
public sealed class HomeController(HomeService home) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<HomeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken) =>
        Ok(await home.GetAsync(
            new InboxViewer(CurrentUserId, User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли")),
            cancellationToken));
}
