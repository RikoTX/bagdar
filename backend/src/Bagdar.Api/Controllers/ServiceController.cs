using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Журнал действий (только чтение, 13.3).</summary>
[Route("api/v1/audit-log")]
public sealed class AuditLogController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-SERVICE", "NFR-11");
}

/// <summary>Расходы на сообщения и запросы к ИИ (13.3).</summary>
[Route("api/v1/usage")]
public sealed class UsageController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult Get() => NotImplementedYet("API-SERVICE", "NFR-12");
}

/// <summary>Сброс демо-данных. Только в демо-режиме (14.3).</summary>
[Route("api/v1/demo")]
public sealed class DemoController : ModuleControllerBase
{
    [HttpPost("reset")]
    public IActionResult Reset() => NotImplementedYet("API-DEMO", "SEED-12");
}
