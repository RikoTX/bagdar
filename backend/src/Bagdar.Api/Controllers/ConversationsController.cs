using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Входящие: диалоги, сообщения, пауза агента, подсказки продавцу (6.2, 6.4).</summary>
[Route("api/v1/conversations")]
public sealed class ConversationsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-INBOX", "FR-201", "FR-207");

    [HttpGet("{id:guid}/messages")]
    public IActionResult Messages(Guid id) => NotImplementedYet("API-INBOX", "FR-202", "FR-203");

    [HttpPost("{id:guid}/messages")]
    public IActionResult Reply(Guid id) => NotImplementedYet("API-INBOX", "FR-204", "FR-206", "FR-403");

    [HttpPost("{id:guid}/pause")]
    public IActionResult Pause(Guid id) => NotImplementedYet("API-INBOX", "FR-204", "HR-5.2.4");

    [HttpPost("{id:guid}/resume")]
    public IActionResult Resume(Guid id) => NotImplementedYet("API-INBOX", "FR-204", "HR-5.2.4");

    [HttpPost("{id:guid}/assign")]
    public IActionResult Assign(Guid id) => NotImplementedYet("API-INBOX", "FR-401");

    [HttpGet("{id:guid}/hints")]
    public IActionResult Hints(Guid id) => NotImplementedYet("API-INBOX", "FR-402", "FR-404", "FR-405");
}
