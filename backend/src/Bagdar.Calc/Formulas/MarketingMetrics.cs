namespace Bagdar.Calc.Formulas;

/// <summary>Проданная позиция для расчёта прибыли до маркетинга.</summary>
/// <param name="Name">Товар и вариант.</param>
/// <param name="Price">Цена продажи за штуку, тенге.</param>
/// <param name="DirectCost">Прямые затраты за штуку, тенге.</param>
/// <param name="Quantity">Количество.</param>
/// <param name="Source">Откуда взята продажа.</param>
public sealed record SoldItem(string Name, decimal Price, decimal DirectCost, int Quantity, string Source);

/// <summary>Маркетинговые метрики (8.2): CPL, CPA, ROMI, прибыль до и после маркетинга, конверсия.</summary>
public static class MarketingMetrics
{
    /// <summary>Предупреждение, когда прибыль считается по средней марже, а не по проданным позициям.</summary>
    public const string AverageMarginWarning =
        "Товары в продажах не указаны: прибыль до маркетинга посчитана как выручка × средняя маржа";

    /// <summary>CPL = Расходы / Заявки.</summary>
    public static Metric Cpl(string id, CalcInput spend, CalcInput leads) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "CPL = Расходы / Заявки",
            [("Расходы", spend), ("Заявки", leads)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoLeads)]);

    /// <summary>CPA = Расходы / Продажи.</summary>
    public static Metric Cpa(string id, CalcInput spend, CalcInput sales) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "CPA = Расходы / Продажи",
            [("Расходы", spend), ("Продажи", sales)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoSales)]);

    /// <summary>Конверсия заявки в продажу = Продажи / Заявки. Доля от 0 до 1.</summary>
    public static Metric Conversion(string id, CalcInput sales, CalcInput leads) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Share,
            "Конверсия = Продажи / Заявки",
            [("Продажи", sales), ("Заявки", leads)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoLeads)]);

    /// <summary>Прибыль до маркетинга = сумма (цена − прямые затраты) по проданным позициям.</summary>
    public static Metric ProfitBeforeMarketing(string id, IReadOnlyList<SoldItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var inputs = items
            .Select(i => ($"{i.Name} × {i.Quantity}", new CalcInput((i.Price - i.DirectCost) * i.Quantity, i.Source)))
            .ToArray();

        return MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Прибыль до маркетинга = Σ (Цена − Прямые затраты) по проданным позициям",
            inputs,
            v => v.Sum(),
            []);
    }

    /// <summary>
    /// Прибыль до маркетинга, когда товары в продажах не указаны: Выручка × Средняя маржа.
    /// Всегда с предупреждением в warnings.
    /// </summary>
    public static Metric ProfitBeforeMarketingByAverageMargin(string id, CalcInput revenue, CalcInput averageMargin) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Прибыль до маркетинга = Выручка × Средняя маржа",
            [("Выручка", revenue), ("Средняя маржа", averageMargin)],
            v => v[0] * v[1],
            [],
            [AverageMarginWarning]);

    /// <summary>Итог после маркетинга = Прибыль до маркетинга − Расходы.</summary>
    public static Metric ResultAfterMarketing(string id, CalcInput profitBeforeMarketing, CalcInput spend) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Итог = Прибыль до маркетинга − Расходы",
            [("Прибыль до маркетинга", profitBeforeMarketing), ("Расходы", spend)],
            v => v[0] - v[1],
            []);

    /// <summary>ROMI = (Прибыль до маркетинга − Расходы) / Расходы × 100 %.</summary>
    public static Metric Romi(string id, CalcInput profitBeforeMarketing, CalcInput spend) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Percent,
            "ROMI = (Прибыль до маркетинга − Расходы) / Расходы × 100%",
            [("Прибыль до маркетинга", profitBeforeMarketing), ("Расходы", spend)],
            v => (v[0] - v[1]) / v[1] * 100,
            [(1, MetricLabels.NoSpend)]);
}
