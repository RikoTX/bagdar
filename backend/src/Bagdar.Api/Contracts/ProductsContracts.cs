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
