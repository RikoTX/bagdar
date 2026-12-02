namespace Bagdar.Calc;

/// <summary>Единица измерения метрики. От неё зависит округление при показе (8.1).</summary>
public enum MetricUnit
{
    /// <summary>Деньги в тенге. При показе округляются до целого тенге.</summary>
    Money,

    /// <summary>Проценты (уже умножены на 100). При показе округляются до 0,1.</summary>
    Percent,

    /// <summary>Доля от 0 до 1 (маржа, конверсия). При показе переводится в проценты и округляется до 0,1.</summary>
    Share,

    /// <summary>Количество (продажи в ТБУ и т. п.). При показе округляется до 0,1.</summary>
    Count,
}

/// <summary>Входное значение расчёта и откуда оно взято. null — данных нет.</summary>
/// <param name="Value">Значение. Деньги — в тенге.</param>
/// <param name="Source">Источник для объяснения в интерфейсе, например «expense: Reel A».</param>
public readonly record struct CalcInput(decimal? Value, string Source);

/// <summary>Вход метрики в объяснении: имя, значение, источник.</summary>
public sealed record MetricInput(string Name, decimal? Value, string Source);

/// <summary>
/// Метрика вместе с объяснением для интерфейса (клик по цифре).
/// Если посчитать нельзя (деление на ноль, нет данных), <see cref="Value"/> = null, а причина — в <see cref="EmptyLabel"/>.
/// </summary>
public sealed record Metric(
    string Id,
    decimal? Value,
    MetricUnit Unit,
    string Formula,
    IReadOnlyList<MetricInput> Inputs,
    IReadOnlyList<string> Warnings,
    string? EmptyLabel)
{
    /// <summary>Использовать результат как вход другой формулы.</summary>
    public CalcInput AsInput(string source) => new(Value, source);

    /// <summary>Значение, округлённое для показа: деньги — до тенге, проценты и доли — до 0,1 %.</summary>
    public decimal? DisplayValue => Value is not { } v
        ? null
        : Unit switch
        {
            MetricUnit.Money => Math.Round(v, 0, MidpointRounding.AwayFromZero),
            MetricUnit.Share => Math.Round(v * 100, 1, MidpointRounding.AwayFromZero),
            _ => Math.Round(v, 1, MidpointRounding.AwayFromZero),
        };
}

/// <summary>Подписи вместо значения, когда посчитать нельзя.</summary>
public static class MetricLabels
{
    public const string NoData = "нет данных";
    public const string NoSales = "нет продаж";
    public const string NoLeads = "нет заявок";
    public const string NoSpend = "нет расходов";
    public const string NoPrice = "нет цены";
    public const string NoPosts = "нет постов";
    public const string NoFollowers = "нет подписчиков";
    public const string NoProfitPerSale = "нет прибыли с продажи";
    public const string NoCustomers = "нет клиентов";
    public const string NoPreviousPeriod = "нет данных за прошлый период";
    public const string NoCost = "нет себестоимости";
}

/// <summary>Сборка метрики: проверка пустых входов и деления на ноль.</summary>
internal static class MetricBuilder
{
    internal static Metric Build(
        string id,
        MetricUnit unit,
        string formula,
        (string Name, CalcInput Input)[] inputs,
        Func<decimal[], decimal> compute,
        (int Index, string Label)[] divisors,
        IReadOnlyList<string>? warnings = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var explained = inputs.Select(i => new MetricInput(i.Name, i.Input.Value, i.Input.Source)).ToArray();
        var notes = warnings ?? [];

        if (inputs.Any(i => i.Input.Value is null))
        {
            return new Metric(id, null, unit, formula, explained, notes, MetricLabels.NoData);
        }

        var values = inputs.Select(i => i.Input.Value!.Value).ToArray();
        foreach (var (index, label) in divisors)
        {
            if (values[index] == 0)
            {
                return new Metric(id, null, unit, formula, explained, notes, label);
            }
        }

        return new Metric(id, compute(values), unit, formula, explained, notes, null);
    }
}
