using Bagdar.Calc;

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
