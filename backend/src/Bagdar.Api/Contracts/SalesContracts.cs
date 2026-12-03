using Bagdar.Calc;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Загруженный файл продаж.</summary>
public sealed record SalesDatasetResponse(
    Guid Id,
    string FileName,
    int RowCount,
    int SkippedCount,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    DateTimeOffset UploadedAt);

/// <summary>
/// Итог загрузки продаж: сколько новых продаж загружено, узнанные столбцы, строки с ошибками и причиной,
/// сколько отменённых заказов не учтено и сколько строк уже было загружено раньше, сколько продаж сопоставлено
/// с каталогом и у скольких нет себестоимости. Dataset = null, если новых продаж в файле нет — загрузка не сохраняется.
/// </summary>
public sealed record SalesUploadResponse(
    SalesDatasetResponse? Dataset,
    string FileName,
    int Loaded,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    IReadOnlyList<ImportColumnResponse> Columns,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<ImportRowErrorResponse> Errors,
    int Cancelled,
    int AlreadyLoaded,
    int MatchedToCatalog,
    int WithoutCost);

/// <summary>Период сводки, даты включительно.</summary>
public sealed record PeriodResponse(DateOnly Start, DateOnly End, int Days);

/// <summary>Показатель сводки: значение за период, за прошлый период и изменение в процентах. Каждый — с формулой и входами.</summary>
public sealed record KpiResponse(string Id, string Title, Metric Current, Metric Previous, Metric Change);

/// <summary>Товар в сводке. Прибыль null, если у его продаж нет себестоимости.</summary>
public sealed record ProductSalesResponse(
    string Name,
    string? Variant,
    decimal Units,
    long Revenue,
    long PreviousRevenue,
    long? Profit,
    decimal? ChangePercent);

/// <summary>Канал продаж: выручка, заказы и доля выручки периода.</summary>
public sealed record ChannelSalesResponse(string Channel, long Revenue, int Orders, decimal SharePercent);

/// <summary>Выручка и заказы за день.</summary>
public sealed record DailySalesResponse(DateOnly Date, long Revenue, int Orders);

/// <summary>
/// Сводка продаж для главной (FR-505). Период заканчивается последней датой в данных, прошлый период — той же длины перед ним.
/// HasData = false, если продаж ещё не загружали: остальные поля тогда пустые.
/// </summary>
public sealed record SalesSummaryResponse(
    bool HasData,
    PeriodResponse? Period,
    PeriodResponse? PreviousPeriod,
    DateOnly? DataStart,
    DateOnly? DataEnd,
    IReadOnlyList<KpiResponse> Kpis,
    IReadOnlyList<ProductSalesResponse> TopProducts,
    IReadOnlyList<ProductSalesResponse> DecliningProducts,
    IReadOnlyList<ChannelSalesResponse> Channels,
    IReadOnlyList<DailySalesResponse> Daily,
    string FormulaVersion);

/// <summary>Строка файла с ошибкой: номер как в Excel, причина и значения сопоставленных столбцов для исправления (FR-504).</summary>
public sealed record SalesPreviewErrorResponse(int Row, string Message, IReadOnlyDictionary<string, string> Values);

/// <summary>
/// Предпросмотр загрузки (FR-502): заголовки файла, сопоставление столбцов (предложенное или присланное),
/// каких обязательных полей не хватает, сколько строк примется и какие строки с ошибками. Ничего не сохраняется.
/// </summary>
public sealed record SalesPreviewResponse(
    string FileName,
    IReadOnlyList<string> Headers,
    IReadOnlyList<ImportColumnResponse> Mapping,
    IReadOnlyList<string> MissingRequired,
    int Accepted,
    int Cancelled,
    int AlreadyLoaded,
    int Excluded,
    IReadOnlyList<SalesPreviewErrorResponse> Errors);

/// <summary>Сохранённая строка продажи для просмотра и правки (FR-504). Суммы — в целых тенге.</summary>
public sealed record SaleRowResponse(
    Guid Id,
    int RowNumber,
    DateOnly SoldOn,
    string? OrderNumber,
    string? Customer,
    string ProductName,
    string? Variant,
    decimal Quantity,
    long Amount,
    long? Cost,
    string? Channel);

public sealed record SaleRowsResponse(int Total, IReadOnlyList<SaleRowResponse> Rows);

/// <summary>Исправленная строка продажи: все поля строки целиком.</summary>
public sealed record SaleRowUpdate(
    Guid Id,
    DateOnly SoldOn,
    string? OrderNumber,
    string? Customer,
    string ProductName,
    string? Variant,
    decimal Quantity,
    long Amount,
    long? Cost,
    string? Channel);

/// <summary>Правка загрузки (FR-504): исправленные строки и исключённые строки. Меняет данные анализа продаж — подтверждение снимается.</summary>
public sealed record SaleRowsPatchRequest(IReadOnlyList<SaleRowUpdate>? Updates, IReadOnlyList<Guid>? Excluded);

public sealed class SaleRowsPatchRequestValidator : AbstractValidator<SaleRowsPatchRequest>
{
    public const int MaxRowsPerRequest = 200;

    public SaleRowsPatchRequestValidator()
    {
        RuleFor(r => r).Must(r => (r.Updates?.Count ?? 0) + (r.Excluded?.Count ?? 0) > 0).WithMessage("Нет изменений");
        RuleFor(r => r.Updates).Must(u => u is null || u.Count <= MaxRowsPerRequest).WithMessage($"За раз можно исправить до {MaxRowsPerRequest} строк");
        RuleFor(r => r.Excluded).Must(e => e is null || e.Count <= MaxRowsPerRequest).WithMessage($"За раз можно исключить до {MaxRowsPerRequest} строк");
        RuleForEach(r => r.Updates).ChildRules(row =>
        {
            row.RuleFor(x => x.ProductName).NotEmpty().WithMessage("Укажите товар").MaximumLength(Products.CatalogParser.MaxNameLength);
            row.RuleFor(x => x.Variant).MaximumLength(200);
            row.RuleFor(x => x.OrderNumber).MaximumLength(100);
            row.RuleFor(x => x.Customer).MaximumLength(200);
            row.RuleFor(x => x.Channel).MaximumLength(100);
            row.RuleFor(x => x.Quantity).GreaterThan(0).WithMessage("Количество должно быть больше нуля");
            row.RuleFor(x => x.Amount).GreaterThanOrEqualTo(0).WithMessage("Сумма не может быть меньше нуля");
            row.RuleFor(x => x.Cost).GreaterThanOrEqualTo(0).WithMessage("Себестоимость не может быть меньше нуля");
            row.RuleFor(x => x.SoldOn).GreaterThanOrEqualTo(new DateOnly(2000, 1, 1)).WithMessage("Дата вне допустимого периода");
        });
    }
}
