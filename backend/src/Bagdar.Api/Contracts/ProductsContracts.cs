using Bagdar.Api.Products;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>
/// Товар каталога (FR-102). Суммы — в целых тенге. Маржа считается сервером: Margin — цена минус прямые затраты,
/// MarginPercent — маржа в процентах от цены с одной цифрой после запятой (null, если цена 0).
/// </summary>
public sealed record ProductResponse(
    Guid Id,
    string Name,
    string? Variant,
    long Price,
    long DirectCost,
    long Margin,
    decimal? MarginPercent,
    bool InStock,
    string? Description,
    DateTimeOffset UpdatedAt);

/// <summary>Столбец файла, который сервер узнал: поле каталога и заголовок из файла.</summary>
public sealed record ImportColumnResponse(string Field, string Header);

/// <summary>Ошибка в строке файла: номер строки как в Excel.</summary>
public sealed record ImportRowErrorResponse(int Row, string Message);

/// <summary>Итог импорта каталога (FR-103): сколько создано и обновлено, что пропущено и почему.</summary>
public sealed record ProductImportResponse(
    int Created,
    int Updated,
    int Skipped,
    IReadOnlyList<ImportColumnResponse> Columns,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<ImportRowErrorResponse> Errors);

/// <summary>Товар, введённый вручную (FR-102, FR-103). Суммы — в целых тенге.</summary>
public sealed record ProductRequest(string Name, string? Variant, long Price, long DirectCost, bool InStock, string? Description);

/// <summary>Те же ограничения, что и у строки импорта (CatalogParser).</summary>
public sealed class ProductRequestValidator : AbstractValidator<ProductRequest>
{
    public ProductRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(CatalogParser.MaxNameLength).WithName("Название");
        RuleFor(r => r.Variant).MaximumLength(CatalogParser.MaxNameLength).WithName("Вариант");
        RuleFor(r => r.Price).GreaterThanOrEqualTo(0).WithName("Цена");
        RuleFor(r => r.DirectCost).GreaterThanOrEqualTo(0).WithName("Себестоимость");
        RuleFor(r => r.Description).MaximumLength(CatalogParser.MaxDescriptionLength).WithName("Описание");
    }
}
