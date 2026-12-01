using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Загрузка таблиц продаж: файл, сопоставление столбцов, правка строк (6.5).</summary>
[Route("api/v1/datasets")]
public sealed class DatasetsController : ModuleControllerBase
{
    [HttpPost]
    public IActionResult Upload() => NotImplementedYet("API-ANALYSIS", "FR-501");

    [HttpPut("{id:guid}/mapping")]
    public IActionResult Mapping(Guid id) => NotImplementedYet("API-ANALYSIS", "FR-502");

    [HttpPatch("{id:guid}/rows")]
    public IActionResult Rows(Guid id) => NotImplementedYet("API-ANALYSIS", "FR-503", "FR-504");
}

/// <summary>Инструменты анализа и проверка результатов человеком (5, 6.5–6.10).</summary>
[Route("api/v1/analyses")]
public sealed class AnalysesController : ModuleControllerBase
{
    [HttpPost]
    public IActionResult Run() => NotImplementedYet("API-ANALYSIS", "FR-505");

    [HttpGet("{id:guid}")]
    public IActionResult Get(Guid id) => NotImplementedYet("API-ANALYSIS", "HR-5.1.7");

    [HttpGet("{id:guid}/explain/{metricId}")]
    public IActionResult Explain(Guid id, string metricId) => NotImplementedYet("API-ANALYSIS", "CALC-8.1", "SCR-UI.1");

    [HttpPost("{id:guid}/submit-review")]
    public IActionResult SubmitReview(Guid id) => NotImplementedYet("API-REVIEW", "HR-5.1.2");

    [HttpPost("{id:guid}/request-changes")]
    public IActionResult RequestChanges(Guid id) => NotImplementedYet("API-REVIEW", "HR-5.1.2");

    [HttpPost("{id:guid}/approve")]
    public IActionResult Approve(Guid id) => NotImplementedYet("API-REVIEW", "HR-5.1.4", "HR-5.1.5");

    [HttpGet("{id:guid}/export")]
    public IActionResult Export(Guid id, [FromQuery] string format) => NotImplementedYet("API-REVIEW", "HR-5.1.3", "FR-1701");
}

/// <summary>Всё, что ждёт проверки: анализы и действия (5).</summary>
[Route("api/v1/review-queue")]
public sealed class ReviewQueueController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-REVIEW", "SCR-08");
}

/// <summary>Очередь подтверждения исходящих действий (5.2).</summary>
[Route("api/v1/actions")]
public sealed class ActionsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-ACTIONS", "HR-5.2.1");

    [HttpPost("{id:guid}/approve")]
    public IActionResult Approve(Guid id) => NotImplementedYet("API-ACTIONS", "HR-5.2.1", "HR-5.2.2");

    [HttpPost("{id:guid}/reject")]
    public IActionResult Reject(Guid id) => NotImplementedYet("API-ACTIONS", "HR-5.2.1");
}
