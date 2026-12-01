using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HealthController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        status = "ok",
        service = "Bagdar.Api",
        time = DateTimeOffset.UtcNow,
    });
}
