using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Products;
using Bagdar.Api.Profile;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Профиль бизнеса (FR-101, FR-106): видят все роли, меняет только владелец.</summary>
[Route("api/v1/business")]
public sealed class BusinessController(BusinessProfileService profile, IValidator<UpdateBusinessProfileRequest> validator) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<BusinessProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAsync(CancellationToken cancellationToken) =>
        Respond(await profile.GetAsync(cancellationToken));

    /// <summary>Полная замена профиля. Дата изменения ставится только полям, которые поменялись.</summary>
    [HttpPut]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<BusinessProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(UpdateBusinessProfileRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await profile.UpdateAsync(request, CurrentUserId, cancellationToken));
    }

    /// <summary>Этап самостоятельности агента (5.2). Видят все, меняет только владелец.</summary>
    [HttpGet("autonomy")]
    [ProducesResponseType<AutonomyResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAutonomyAsync(CancellationToken cancellationToken) =>
        Respond(await profile.GetAutonomyAsync(cancellationToken));

    [HttpPut("autonomy")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<AutonomyResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> SetAutonomyAsync(
        SetAutonomyRequest request, IValidator<SetAutonomyRequest> autonomyValidator, CancellationToken cancellationToken)
    {
        var validation = await autonomyValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await profile.SetAutonomyAsync(request.Stage, request.Off, CurrentUserId, cancellationToken));
    }

    /// <summary>Лимиты расходов и параметры правил с расходом за месяц (NFR-12, 8.3.3). Только владелец.</summary>
    [HttpGet("limits")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<LimitsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> GetLimitsAsync(Bagdar.Api.Playbooks.LimitsService limits, CancellationToken cancellationToken) =>
        Ok(await limits.GetAsync(cancellationToken));

    [HttpPut("limits")]
    [Authorize(Policy = Policies.ManageChannelsUsersLimits)]
    [ProducesResponseType<LimitsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> SetLimitsAsync(
        UpdateLimitsRequest request, IValidator<UpdateLimitsRequest> limitsValidator, Bagdar.Api.Playbooks.LimitsService limits, CancellationToken cancellationToken)
    {
        var validation = await limitsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Ok(await limits.UpdateAsync(request, CurrentUserId, cancellationToken));
    }
}

/// <summary>Каталог товаров и услуг (6.1): список, импорт из CSV/Excel и файл-пример.</summary>
[Route("api/v1/products")]
public sealed class ProductsController(ProductsService products, IValidator<ProductRequest> validator) : ModuleControllerBase
{
    /// <summary>Активные товары бизнеса с маржой.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProductResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(cancellationToken));

    /// <summary>Добавить товар вручную (FR-102, FR-103).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(ProductRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await products.CreateAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Изменить товар. Маржа пересчитывается сервером.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<ProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, ProductRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await products.UpdateAsync(id, request, CurrentUserId, cancellationToken));
    }

    /// <summary>Убрать товар из каталога. Ссылки продаж и контент-плана на него сохраняются.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await products.DeleteAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();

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

/// <summary>FAQ бизнеса (FR-104): видят все роли, меняет только владелец.</summary>
[Route("api/v1/faq")]
public sealed class FaqController(KnowledgeService knowledge, IValidator<FaqItemRequest> validator) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<FaqItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await knowledge.ListFaqAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<FaqItemResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(FaqItemRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return StatusCode(StatusCodes.Status201Created, await knowledge.CreateFaqAsync(request, CurrentUserId, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<FaqItemResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, FaqItemRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await knowledge.UpdateFaqAsync(id, request, CurrentUserId, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await knowledge.DeleteFaqAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();
}

/// <summary>Акции. Агент упоминает скидки только отсюда (7.4). Видят все роли, меняет только владелец.</summary>
[Route("api/v1/promotions")]
public sealed class PromotionsController(KnowledgeService knowledge, IValidator<PromotionRequest> validator) : ModuleControllerBase
{
    /// <summary>Акции со статусом на сегодня: идущие, будущие, закончившиеся.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PromotionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await knowledge.ListPromotionsAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<PromotionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> CreateAsync(PromotionRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return StatusCode(StatusCodes.Status201Created, await knowledge.CreatePromotionAsync(request, CurrentUserId, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType<PromotionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateAsync(Guid id, PromotionRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await knowledge.UpdatePromotionAsync(id, request, CurrentUserId, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.ManageBusiness)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await knowledge.DeletePromotionAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();
}
