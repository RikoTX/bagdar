using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Products;
using Microsoft.AspNetCore.Authorization;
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

/// <summary>Каталог товаров и услуг (6.1): список, импорт из CSV/Excel и файл-пример.</summary>
[Route("api/v1/products")]
public sealed class ProductsController(ProductsService products) : ModuleControllerBase
{
    /// <summary>Активные товары бизнеса с маржой.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProductResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(cancellationToken));

    [HttpPost]
    public IActionResult Create() => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpPut("{id:guid}")]
    public IActionResult Update(Guid id) => NotImplementedYet("API-BUSINESS", "FR-102");

    [HttpDelete("{id:guid}")]
    public IActionResult Delete(Guid id) => NotImplementedYet("API-BUSINESS", "FR-102");

    /// <summary>
    /// Импорт каталога из .xlsx или .csv (FR-103), поле формы file. Товары с тем же названием и вариантом обновляются,
    /// строки с ошибками пропускаются и перечисляются в ответе.
    /// </summary>
    [HttpPost("import")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [RequestSizeLimit(ProductsService.MaxFileBytes + 64 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<ProductImportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ImportAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return Problem(ProductsService.InvalidFile("Выберите файл .xlsx или .csv"));
        }

        if (file.Length > ProductsService.MaxFileBytes)
        {
            return Problem(ProductsService.InvalidFile("Файл больше 5 МБ. Разбейте каталог на части"));
        }

        await using var content = file.OpenReadStream();
        return Respond(await products.ImportAsync(content, file.FileName, CurrentUserId, cancellationToken));
    }

    /// <summary>Файл-пример каталога: format=xlsx (по умолчанию) или csv.</summary>
    [HttpGet("import/template")]
    [Produces(CatalogTemplate.XlsxContentType, "text/csv")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public IActionResult Template([FromQuery] string? format) =>
        string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)
            ? File(CatalogTemplate.BuildCsv(), CatalogTemplate.CsvContentType, "bagdar-katalog-primer.csv")
            : File(CatalogTemplate.BuildXlsx(), CatalogTemplate.XlsxContentType, "bagdar-katalog-primer.xlsx");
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
