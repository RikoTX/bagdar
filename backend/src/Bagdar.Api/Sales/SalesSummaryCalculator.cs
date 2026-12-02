using Bagdar.Api.Contracts;
using Bagdar.Api.Products;
using Bagdar.Calc;
using Bagdar.Calc.Formulas;

namespace Bagdar.Api.Sales;

/// <summary>Продажа для расчёта сводки: одна позиция заказа.</summary>
public sealed record SaleFact(
    DateOnly SoldOn,
    string OrderKey,
    string? CustomerKey,
    string ProductName,
    string? Variant,
    decimal Quantity,
    long Amount,
    long? Cost,
    string? Channel);

/// <summary>
/// Сводка продаж за период и сравнение с прошлым периодом той же длины (FR-505).
/// Все цифры считаются формулами Bagdar.Calc, поэтому у каждой есть объяснение.
/// </summary>
public static class SalesSummaryCalculator
{
    public static readonly int[] AllowedDays = [7, 30, 90, 365];

    private const int TopCount = 5;
    private const decimal DeclineThresholdPercent = -30m;
    private const decimal DeclineMinShareOfPrevious = 0.02m;
    private const string NoChannel = "Не указан";

    public static SalesSummaryResponse Build(IReadOnlyList<SaleFact> sales, int days)
    {
        ArgumentNullException.ThrowIfNull(sales);
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        if (sales.Count == 0)
        {
            return new SalesSummaryResponse(false, null, null, null, null, [], [], [], [], [], CalcVersion.Formulas);
        }

        var dataStart = sales.Min(s => s.SoldOn);
        var end = sales.Max(s => s.SoldOn);
        var start = end.AddDays(-(days - 1));
        var previousEnd = start.AddDays(-1);
        var previousStart = previousEnd.AddDays(-(days - 1));

        var current = sales.Where(s => s.SoldOn >= start && s.SoldOn <= end).ToList();
        var previous = sales.Where(s => s.SoldOn >= previousStart && s.SoldOn <= previousEnd).ToList();

        // Первая покупка клиента по всем данным — чтобы понять, повторный он или новый
        var firstPurchase = sales
            .Where(s => s.CustomerKey is not null)
            .GroupBy(s => s.CustomerKey!)
            .ToDictionary(g => g.Key, g => g.Min(s => s.SoldOn), StringComparer.Ordinal);

        var currentTotals = Totals(current, start, firstPurchase);
        var previousTotals = Totals(previous, previousStart, firstPurchase);
        var hasCustomers = firstPurchase.Count > 0;

        var kpis = new List<KpiResponse>
        {
            Kpi("revenue", "Выручка", t => SalesMetrics.Revenue("revenue", Input(t.Revenue, t.Source)), currentTotals, previousTotals, points: false),
            Kpi("orders", "Заказы", t => SalesMetrics.Orders("orders", Input(t.Orders, t.Source)), currentTotals, previousTotals, points: false),
            Kpi("average_check", "Средний чек", t => SalesMetrics.AverageCheck("average_check", Input(t.Revenue, t.Source), Input(t.Orders, t.Source)), currentTotals, previousTotals, points: false),
            Kpi("gross_profit", "Валовая прибыль", t => SalesMetrics.GrossProfit("gross_profit", Input(t.RevenueWithCost, t.Source), Input(t.Cost, t.CostSource), t.WithoutCost), currentTotals, previousTotals, points: false),
            Kpi("gross_margin", "Валовая маржа", t => SalesMetrics.GrossMargin("gross_margin", Input(t.RevenueWithCost - t.Cost, t.Source), Input(t.RevenueWithCost, t.Source), t.WithoutCost), currentTotals, previousTotals, points: true),
        };

        if (hasCustomers)
        {
            kpis.Add(Kpi(
                "repeat_share",
                "Повторные покупатели",
                t => SalesMetrics.RepeatCustomerShare("repeat_share", Input(t.RepeatCustomers, t.CustomerSource), Input(t.Customers, t.CustomerSource)),
                currentTotals,
                previousTotals,
                points: true));
        }

        var products = ProductRows(current, previous);
        var previousRevenue = previousTotals.Revenue;
        var top = products.Where(p => p.Revenue > 0).OrderByDescending(p => p.Revenue).Take(TopCount).ToList();
        var declining = products
            .Where(p => p.PreviousRevenue > 0
                && p.PreviousRevenue >= previousRevenue * DeclineMinShareOfPrevious
                && p.ChangePercent is { } change && change <= DeclineThresholdPercent)
            .OrderByDescending(p => p.PreviousRevenue - p.Revenue)
            .Take(TopCount)
            .ToList();

        return new SalesSummaryResponse(
            true,
            new PeriodResponse(start, end, days),
            new PeriodResponse(previousStart, previousEnd, days),
            dataStart,
            end,
            kpis,
            top,
            declining,
            Channels(current, currentTotals.Revenue),
            Daily(current, start, end),
            CalcVersion.Formulas);
    }

    private static KpiResponse Kpi(string id, string title, Func<PeriodTotals, Metric> metric, PeriodTotals current, PeriodTotals previous, bool points)
    {
        var now = metric(current);
        var before = metric(previous);
        var change = points
            ? SalesMetrics.ChangePoints($"{id}_change", now.AsInput($"{id}: {current.Label}"), before.AsInput($"{id}: {previous.Label}"))
            : SalesMetrics.Change($"{id}_change", now.AsInput($"{id}: {current.Label}"), before.AsInput($"{id}: {previous.Label}"));
        return new KpiResponse(id, title, now, before, change);
    }

    private static CalcInput Input(decimal value, string source) => new(value, source);

    private sealed record PeriodTotals(
        decimal Revenue,
        decimal Orders,
        decimal RevenueWithCost,
        decimal Cost,
        int WithoutCost,
        decimal Customers,
        decimal RepeatCustomers,
        string Label,
        string Source,
        string CostSource,
        string CustomerSource);

    private static PeriodTotals Totals(List<SaleFact> sales, DateOnly start, Dictionary<string, DateOnly> firstPurchase)
    {
        var withCost = sales.Where(s => s.Cost is not null).ToList();
        var customers = sales.Where(s => s.CustomerKey is not null).GroupBy(s => s.CustomerKey!).ToList();
        var repeat = customers.Count(g => firstPurchase[g.Key] < start || g.Select(s => s.OrderKey).Distinct(StringComparer.Ordinal).Count() >= 2);

        var end = sales.Count > 0 ? sales.Max(s => s.SoldOn) : start;
        var label = sales.Count > 0 ? $"{start:dd.MM.yyyy}–{end:dd.MM.yyyy}" : $"с {start:dd.MM.yyyy}, продаж нет";
        return new PeriodTotals(
            sales.Sum(s => s.Amount),
            sales.Select(s => s.OrderKey).Distinct(StringComparer.Ordinal).Count(),
            withCost.Sum(s => s.Amount),
            withCost.Sum(s => s.Cost!.Value),
            sales.Count - withCost.Count,
            customers.Count,
            repeat,
            label,
            $"загруженные продажи: {sales.Count} строк, {label}",
            $"себестоимость из каталога или файла: {withCost.Count} строк, {label}",
            $"клиенты из файла продаж: {customers.Count}, {label}");
    }

    private static List<ProductSalesResponse> ProductRows(List<SaleFact> current, List<SaleFact> previous)
    {
        var previousByKey = previous
            .GroupBy(s => CatalogParser.ProductKey(s.ProductName, s.Variant))
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Amount), StringComparer.Ordinal);

        var rows = current
            .GroupBy(s => CatalogParser.ProductKey(s.ProductName, s.Variant))
            .Select(g =>
            {
                var first = g.First();
                var revenue = g.Sum(s => s.Amount);
                var before = previousByKey.GetValueOrDefault(g.Key);
                var withCost = g.Where(s => s.Cost is not null).ToList();
                return new ProductSalesResponse(
                    first.ProductName,
                    first.Variant,
                    g.Sum(s => s.Quantity),
                    revenue,
                    before,
                    withCost.Count > 0 ? withCost.Sum(s => s.Amount - s.Cost!.Value) : null,
                    ChangePercent(revenue, before));
            })
            .ToList();

        // Товары, которые продавались раньше, а в этом периоде — нет
        var currentKeys = current.Select(s => CatalogParser.ProductKey(s.ProductName, s.Variant)).ToHashSet(StringComparer.Ordinal);
        rows.AddRange(previous
            .GroupBy(s => CatalogParser.ProductKey(s.ProductName, s.Variant))
            .Where(g => !currentKeys.Contains(g.Key))
            .Select(g => new ProductSalesResponse(g.First().ProductName, g.First().Variant, 0, 0, g.Sum(s => s.Amount), null, -100m)));
        return rows;
    }

    private static decimal? ChangePercent(long current, long previous) =>
        previous > 0 ? Math.Round((current - previous) * 100m / previous, 1, MidpointRounding.AwayFromZero) : null;

    private static List<ChannelSalesResponse> Channels(List<SaleFact> current, decimal revenue) =>
        current
            .GroupBy(s => s.Channel ?? NoChannel, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var channelRevenue = g.Sum(s => s.Amount);
                return new ChannelSalesResponse(
                    g.First().Channel ?? NoChannel,
                    channelRevenue,
                    g.Select(s => s.OrderKey).Distinct(StringComparer.Ordinal).Count(),
                    revenue > 0 ? Math.Round(channelRevenue * 100m / revenue, 1, MidpointRounding.AwayFromZero) : 0);
            })
            .OrderByDescending(c => c.Revenue)
            .ToList();

    private static List<DailySalesResponse> Daily(List<SaleFact> current, DateOnly start, DateOnly end)
    {
        var byDay = current.GroupBy(s => s.SoldOn).ToDictionary(g => g.Key);
        var days = new List<DailySalesResponse>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            days.Add(byDay.TryGetValue(day, out var g)
                ? new DailySalesResponse(day, g.Sum(s => s.Amount), g.Select(s => s.OrderKey).Distinct(StringComparer.Ordinal).Count())
                : new DailySalesResponse(day, 0, 0));
        }

        return days;
    }
}
