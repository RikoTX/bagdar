namespace Bagdar.Calc.Formulas;

/// <summary>Юнит-экономика (8.2): маржа, прибыль с продажи, LTV, точка безубыточности.</summary>
public static class UnitEconomics
{
    /// <summary>Маржа = (Цена − Прямые затраты) / Цена. Доля от 0 до 1.</summary>
    public static Metric Margin(string id, CalcInput price, CalcInput directCost) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Share,
            "Маржа = (Цена − Прямые затраты) / Цена",
            [("Цена", price), ("Прямые затраты", directCost)],
            v => (v[0] - v[1]) / v[0],
            [(0, MetricLabels.NoPrice)]);

    /// <summary>Прибыль с продажи = Средний чек × Маржа. Она же безубыточный (предельный) CPA первой продажи.</summary>
    public static Metric ProfitPerSale(string id, CalcInput averageCheck, CalcInput margin) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Прибыль с продажи = Средний чек × Маржа",
            [("Средний чек", averageCheck), ("Маржа", margin)],
            v => v[0] * v[1],
            []);

    /// <summary>LTV по прибыли = Средний чек × Маржа × Число покупок.</summary>
    public static Metric Ltv(string id, CalcInput averageCheck, CalcInput margin, CalcInput purchases) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "LTV = Средний чек × Маржа × Число покупок",
            [("Средний чек", averageCheck), ("Маржа", margin), ("Число покупок", purchases)],
            v => v[0] * v[1] * v[2],
            []);

    /// <summary>Точка безубыточности в продажах: ТБУ = (Постоянные расходы + Маркетинг) / Прибыль с продажи.</summary>
    public static Metric BreakEvenSales(string id, CalcInput fixedCosts, CalcInput marketing, CalcInput profitPerSale) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Count,
            "ТБУ = (Постоянные расходы + Маркетинг) / Прибыль с продажи",
            [("Постоянные расходы", fixedCosts), ("Маркетинг", marketing), ("Прибыль с продажи", profitPerSale)],
            v => (v[0] + v[1]) / v[2],
            [(2, MetricLabels.NoProfitPerSale)]);
}
