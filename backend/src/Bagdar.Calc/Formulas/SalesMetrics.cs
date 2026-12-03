namespace Bagdar.Calc.Formulas;

/// <summary>Сводка продаж (FR-505): выручка, заказы, средний чек, валовая прибыль и маржа, повторные покупатели, изменение к прошлому периоду.</summary>
public static class SalesMetrics
{
    /// <summary>Выручка = Сумма продаж за период.</summary>
    public static Metric Revenue(string id, CalcInput salesTotal) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Выручка = Сумма продаж за период",
            [("Сумма продаж", salesTotal)],
            v => v[0],
            []);

    /// <summary>Заказы = Число разных заказов за период.</summary>
    public static Metric Orders(string id, CalcInput orders) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Count,
            "Заказы = Число разных заказов за период",
            [("Заказы", orders)],
            v => v[0],
            []);

    /// <summary>Средний чек = Выручка / Заказы.</summary>
    public static Metric AverageCheck(string id, CalcInput revenue, CalcInput orders) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Средний чек = Выручка / Заказы",
            [("Выручка", revenue), ("Заказы", orders)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoSales)]);

    /// <summary>
    /// Валовая прибыль = Выручка с известной себестоимостью − Себестоимость.
    /// Продажи без себестоимости в прибыль не входят — об этом предупреждение.
    /// </summary>
    public static Metric GrossProfit(string id, CalcInput revenueWithCost, CalcInput cost, int salesWithoutCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(salesWithoutCost);
        return MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "Валовая прибыль = Выручка с известной себестоимостью − Себестоимость",
            [("Выручка с известной себестоимостью", revenueWithCost), ("Себестоимость", cost)],
            v => v[0] - v[1],
            [(0, MetricLabels.NoCost)],
            CostWarnings(salesWithoutCost));
    }

    /// <summary>Валовая маржа = Валовая прибыль / Выручка с известной себестоимостью. Доля от 0 до 1.</summary>
    public static Metric GrossMargin(string id, CalcInput grossProfit, CalcInput revenueWithCost, int salesWithoutCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(salesWithoutCost);
        return MetricBuilder.Build(
            id,
            MetricUnit.Share,
            "Валовая маржа = Валовая прибыль / Выручка с известной себестоимостью",
            [("Валовая прибыль", grossProfit), ("Выручка с известной себестоимостью", revenueWithCost)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoCost)],
            CostWarnings(salesWithoutCost));
    }

    /// <summary>Доля повторных покупателей = Покупатели, у которых это не первый заказ / Покупатели за период.</summary>
    public static Metric RepeatCustomerShare(string id, CalcInput repeatCustomers, CalcInput customers) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Share,
            "Доля повторных = Покупатели с повторным заказом / Покупатели за период",
            [("Покупатели с повторным заказом", repeatCustomers), ("Покупатели за период", customers)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoCustomers)]);

    /// <summary>Доля RFM-группы = Клиенты группы / Все клиенты (8.3). Доля от 0 до 1.</summary>
    public static Metric RfmGroupShare(string id, string group, CalcInput groupCustomers, CalcInput customers) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Share,
            $"Доля группы «{group}» = Клиенты группы / Все клиенты",
            [($"Клиенты группы «{group}»", groupCustomers), ("Все клиенты", customers)],
            v => v[0] / v[1],
            [(1, MetricLabels.NoCustomers)]);

    /// <summary>Изменение = (Текущий период − Прошлый период) / Прошлый период × 100. В процентах.</summary>
    public static Metric Change(string id, CalcInput current, CalcInput previous) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Percent,
            "Изменение = (Текущий период − Прошлый период) / Прошлый период × 100",
            [("Текущий период", current), ("Прошлый период", previous)],
            v => (v[0] - v[1]) / v[1] * 100,
            [(1, MetricLabels.NoPreviousPeriod)]);

    /// <summary>
    /// Изменение доли (маржа, доля повторных) = (Текущий период − Прошлый период) × 100, в процентных пунктах.
    /// Входы — доли от 0 до 1.
    /// </summary>
    public static Metric ChangePoints(string id, CalcInput current, CalcInput previous) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Percent,
            "Изменение = (Текущий период − Прошлый период) × 100, процентных пунктов",
            [("Текущий период", current), ("Прошлый период", previous)],
            v => (v[0] - v[1]) * 100,
            []);

    private static string[] CostWarnings(int salesWithoutCost) =>
        salesWithoutCost > 0
            ? [$"У {salesWithoutCost} продаж нет себестоимости: их нет в каталоге и в файле. В прибыль они не вошли"]
            : [];
}
