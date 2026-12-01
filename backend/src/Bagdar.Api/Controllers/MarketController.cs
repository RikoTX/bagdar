using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Конкуренты: ручной ввод с источником и датой проверки (6.7).</summary>
[Route("api/v1/competitors")]
public sealed class CompetitorsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-COMPETITORS", "FR-701", "FR-702");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-COMPETITORS", "FR-703", "FR-704");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-COMPETITORS", "FR-703", "FR-704");
}

/// <summary>Партнёры и коллаборации (6.8).</summary>
[Route("api/v1/partners")]
public sealed class PartnersController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-COMPETITORS", "FR-801");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-COMPETITORS", "FR-801", "FR-803");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-COMPETITORS", "FR-802", "FR-803");
}
