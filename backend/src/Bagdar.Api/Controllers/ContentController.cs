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
