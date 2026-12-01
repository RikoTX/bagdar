using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Лиды и мини-CRM (6.3).</summary>
[Route("api/v1/leads")]
public sealed class LeadsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-CRM", "FR-307");

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => NotImplementedYet("API-CRM", "FR-306");

    [HttpPatch("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-CRM", "FR-302", "FR-304");

    [HttpPost("{id:guid}/sales")]
    public IActionResult MarkSale(Guid id) => NotImplementedYet("API-CRM", "FR-305", "FR-1204");
}
