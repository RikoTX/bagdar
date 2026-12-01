using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Подключение каналов (11).</summary>
[Route("api/v1/channels")]
public sealed class ChannelsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-CHANNELS", "CH-11.1");

    [HttpPost]
    public IActionResult Connect() => NotImplementedYet("API-CHANNELS", "CH-11.10");

    [HttpDelete("{id:guid}")]
    public IActionResult Disconnect(Guid id) => NotImplementedYet("API-CHANNELS");
}

/// <summary>Вебхуки каналов: подпись, быстрый 200, обработка в фоне, дедупликация (11).</summary>
[Route("api/v1/webhooks")]
public sealed class WebhooksController : ModuleControllerBase
{
    [HttpGet("whatsapp")]
    public IActionResult VerifyWhatsApp() => NotImplementedYet("API-WEBHOOKS", "CH-11.3");

    [HttpPost("whatsapp")]
    public IActionResult WhatsApp() => NotImplementedYet("API-WEBHOOKS", "CH-11.3", "CH-11.8");

    [HttpGet("instagram")]
    public IActionResult VerifyInstagram() => NotImplementedYet("API-WEBHOOKS", "CH-11.4");

    [HttpPost("instagram")]
    public IActionResult Instagram() => NotImplementedYet("API-WEBHOOKS", "CH-11.4", "CH-11.8");

    [HttpPost("telegram/{secret}")]
    public IActionResult Telegram(string secret) => NotImplementedYet("API-WEBHOOKS", "CH-11.6", "CH-11.8");
}

/// <summary>Чат-симулятор: сообщение «как будто от клиента». Только в демо-режиме (11).</summary>
[Route("api/v1/simulator")]
public sealed class SimulatorController : ModuleControllerBase
{
    [HttpPost("messages")]
    public IActionResult Send() => NotImplementedYet("API-SIMULATOR", "CH-11.2");
}
