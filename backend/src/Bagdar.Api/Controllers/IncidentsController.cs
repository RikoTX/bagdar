using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Кризисный центр: инциденты, 10 шагов, черновики заявлений (6.13).</summary>
[Route("api/v1/incidents")]
public sealed class IncidentsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-CRISIS", "FR-1309");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-CRISIS", "FR-1301");

    [HttpPatch("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-CRISIS", "FR-1302", "FR-1304");

    [HttpPatch("{id:guid}/steps/{step:int:range(1,10)}")]
    public IActionResult UpdateStep(Guid id, int step) => NotImplementedYet("API-CRISIS", "FR-1303");

    [HttpPost("{id:guid}/statements")]
    public IActionResult DraftStatement(Guid id) => NotImplementedYet("API-CRISIS", "FR-1305", "FR-1306");
}

/// <summary>Инструкции продаж и кризиса с версиями (3, 7.6).</summary>
[Route("api/v1/playbooks")]
public sealed class PlaybooksController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-PLAYBOOKS");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-PLAYBOOKS");

    [HttpPost("{id:guid}/activate")]
    public IActionResult Activate(Guid id) => NotImplementedYet("API-PLAYBOOKS", "ROLE-02");
}
