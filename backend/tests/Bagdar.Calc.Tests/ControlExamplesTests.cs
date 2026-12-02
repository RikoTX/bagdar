using Bagdar.Calc.Formulas;

namespace Bagdar.Calc.Tests;

/// <summary>Контрольные примеры раздела 8.4: таблица CPA, рентабельность товаров, рынок, коллаборация.</summary>
public class ControlExamplesTests
{
    private static readonly CalcInput AverageMargin = new(0.4m, "средняя маржа бизнеса");

    [Fact]
    public void ReelARowMatchesTable() =>
        AssertCpaRow(spend: 60_000, leads: 40, sales: 8, revenue: 120_000, cpl: 1_500, cpa: 7_500, result: -12_000, romi: -20);

    [Fact]
    public void ReelBRowMatchesTable() =>
        AssertCpaRow(spend: 20_000, leads: 18, sales: 6, revenue: 90_000, cpl: 1_111, cpa: 3_333, result: 16_000, romi: 80);

    [Fact]
    public void PostCRowMatchesTableWithNoSalesLabel() =>
        AssertCpaRow(spend: 10_000, leads: 4, sales: 0, revenue: 0, cpl: 2_500, cpa: null, result: -10_000, romi: -100);

    [Fact]
    public void TotalRowMatchesTable() =>
        AssertCpaRow(spend: 90_000, leads: 62, sales: 14, revenue: 210_000, cpl: 1_452, cpa: 6_429, result: -6_000, romi: -6.7m);

    [Fact]
    public void CpaComesWithExplanation()
    {
        var cpa = MarketingMetrics.Cpa(
            "cpa.reel_a",
            new CalcInput(60_000, "expense: Reel A"),
            new CalcInput(8, "мини-CRM, код ПЛАТЬЕ"));

        Assert.Equal("cpa.reel_a", cpa.Id);
        Assert.Equal(7_500m, cpa.Value);
        Assert.Equal("CPA = Расходы / Продажи", cpa.Formula);
        Assert.Equal(
            [
                new MetricInput("Расходы", 60_000, "expense: Reel A"),
                new MetricInput("Продажи", 8, "мини-CRM, код ПЛАТЬЕ"),
            ],
            cpa.Inputs);
        Assert.Empty(cpa.Warnings);
        Assert.Null(cpa.EmptyLabel);
    }

    [Theory]
    [InlineData("Платье", 15_000, 9_000, 6_000, 40)]
    [InlineData("Футболка", 7_000, 4_900, 2_100, 30)]
    [InlineData("Комплект", 22_000, 13_200, 8_800, 40)]
    public void ProductProfitabilityMatchesTable(string product, int price, int directCost, int profit, int marginPercent)
    {
        var margin = UnitEconomics.Margin($"margin.{product}", new CalcInput(price, product), new CalcInput(directCost, product));
        var profitPerSale = UnitEconomics.ProfitPerSale(
            $"profit.{product}", new CalcInput(price, product), margin.AsInput("маржа"));

        Assert.Equal(marginPercent, margin.DisplayValue);
        Assert.Equal(profit, profitPerSale.DisplayValue);
    }

    [Fact]
    public void MarketSizeMatchesExample()
    {
        var tam = AudienceMetrics.Tam(
            "tam", new CalcInput(100_000, "оценка"), new CalcInput(3, "оценка"), new CalcInput(15_000, "средний чек"));
        var sam = AudienceMetrics.Sam("sam", tam.AsInput("TAM"), new CalcInput(0.3m, "d_SAM"));
        var som = AudienceMetrics.Som("som", sam.AsInput("SAM"), new CalcInput(0.01m, "d_SOM"));

        Assert.Equal(4_500_000_000m, tam.DisplayValue);
        Assert.Equal(1_350_000_000m, sam.DisplayValue);
        Assert.Equal(13_500_000m, som.DisplayValue);
    }

    [Fact]
    public void CollaborationCpaMatchesExample()
    {
        var cpa = MarketingMetrics.Cpa(
            "cpa.collab", new CalcInput(15_000, "расход: Салон красоты"), new CalcInput(3, "мини-CRM, код КРАСОТА"));
        var cpl = MarketingMetrics.Cpl(
            "cpl.collab", new CalcInput(15_000, "расход: Салон красоты"), new CalcInput(12, "мини-CRM, код КРАСОТА"));

        Assert.Equal(5_000m, cpa.DisplayValue);
        Assert.Equal(1_250m, cpl.DisplayValue);
    }

    private static void AssertCpaRow(
        decimal spend, decimal leads, decimal sales, decimal revenue,
        decimal cpl, decimal? cpa, decimal result, decimal romi)
    {
        var spendInput = new CalcInput(spend, "expense");
        var cplMetric = MarketingMetrics.Cpl("cpl", spendInput, new CalcInput(leads, "мини-CRM"));
        var cpaMetric = MarketingMetrics.Cpa("cpa", spendInput, new CalcInput(sales, "мини-CRM"));
        var profit = MarketingMetrics.ProfitBeforeMarketingByAverageMargin(
            "profit", new CalcInput(revenue, "мини-CRM"), AverageMargin);
        var resultMetric = MarketingMetrics.ResultAfterMarketing("result", profit.AsInput("прибыль до маркетинга"), spendInput);
        var romiMetric = MarketingMetrics.Romi("romi", profit.AsInput("прибыль до маркетинга"), spendInput);

        Assert.Equal(cpl, cplMetric.DisplayValue);
        Assert.Equal(cpa, cpaMetric.DisplayValue);
        if (cpa is null)
        {
            Assert.Equal(MetricLabels.NoSales, cpaMetric.EmptyLabel);
        }

        Assert.Contains(MarketingMetrics.AverageMarginWarning, profit.Warnings);
        Assert.Equal(result, resultMetric.DisplayValue);
        Assert.Equal(romi, romiMetric.DisplayValue);
    }
}
