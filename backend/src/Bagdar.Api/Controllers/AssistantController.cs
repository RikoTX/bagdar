using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Помощник: вопросы команды агенту (6.14).</summary>
[Route("api/v1/assistant")]
public sealed class AssistantController : ModuleControllerBase
{
    [HttpPost("messages")]
    public IActionResult Ask() => NotImplementedYet("API-ASSISTANT", "FR-1401", "FR-1402");
}
