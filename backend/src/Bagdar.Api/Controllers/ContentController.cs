using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Контент-план и карточки публикаций (6.11).</summary>
[Route("api/v1/posts")]
public sealed class PostsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-CONTENT", "FR-1102");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-CONTENT", "FR-1102");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-CONTENT", "FR-1102");

    [HttpPost("generate-plan")]
    public IActionResult GeneratePlan() => NotImplementedYet("API-CONTENT", "FR-1101", "FR-1103");

    [HttpPost("{id:guid}/approve")]
    public IActionResult Approve(Guid id) => NotImplementedYet("API-CONTENT", "FR-1101");

    [HttpPost("{id:guid}/published")]
    public IActionResult Published(Guid id) => NotImplementedYet("API-CONTENT", "FR-1104");

    [HttpPost("{id:guid}/metrics")]
    public IActionResult Metrics(Guid id) => NotImplementedYet("API-CONTENT", "FR-1202");
}

/// <summary>Расходы на публикации и кампании (6.12).</summary>
[Route("api/v1/expenses")]
public sealed class ExpensesController : ModuleControllerBase
{
    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-CONTENT", "FR-1203");
}

/// <summary>Недельный отчёт и таблица CPA (6.12).</summary>
[Route("api/v1/reports")]
public sealed class ReportsController : ModuleControllerBase
{
    [HttpPost("weekly")]
    public IActionResult Weekly() => NotImplementedYet("API-REPORTS", "FR-1201", "FR-1202");

    [HttpGet("cpa")]
    public IActionResult Cpa() => NotImplementedYet("API-REPORTS", "FR-1203", "FR-1204", "FR-1205");
}
