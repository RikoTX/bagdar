using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Профиль бизнеса и настройки (6.1).</summary>
[Route("api/v1/business")]
public sealed class BusinessController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult Get() => NotImplementedYet("API-BUSINESS", "FR-101");

    [HttpPut]
    public IActionResult Update() => NotImplementedYet("API-BUSINESS", "FR-101", "FR-106");
}

/// <summary>Каталог товаров и услуг (6.1).</summary>
[Route("api/v1/products")]
public sealed class ProductsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id) => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpPost("import")]
    public IActionResult Import() => NotImplementedYet("API-BUSINESS", "FR-103");
}

/// <summary>FAQ бизнеса (6.1).</summary>
[Route("api/v1/faq")]
public sealed class FaqController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-BUSINESS", "FR-104");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-BUSINESS", "FR-104");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-BUSINESS", "FR-104");

    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id) => NotImplementedYet("API-BUSINESS", "FR-104");
}

/// <summary>Акции. Агент упоминает скидки только отсюда (7.4).</summary>
[Route("api/v1/promotions")]
public sealed class PromotionsController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-BUSINESS", "AI-7.4");

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-BUSINESS", "AI-7.4");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-BUSINESS", "AI-7.4");

    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id) => NotImplementedYet("API-BUSINESS", "AI-7.4");
}

/// <summary>Пользователи бизнеса и роли (3).</summary>
[Route("api/v1/members")]
public sealed class MembersController : ModuleControllerBase
{
    [HttpGet]
    public IActionResult List() => NotImplementedYet("API-BUSINESS", "ROLE-04");

    [HttpPost]
    public IActionResult Invite() => NotImplementedYet("API-BUSINESS", "ROLE-04");

    [HttpDelete("{id:guid}")]
    public IActionResult Remove(Guid id) => NotImplementedYet("API-BUSINESS", "ROLE-04");
}
