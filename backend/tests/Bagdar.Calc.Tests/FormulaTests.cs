using Bagdar.Calc.Formulas;

namespace Bagdar.Calc.Tests;

/// <summary>Общие правила 8.1 и формулы 8.2 вне таблиц 8.4.</summary>
public class FormulaTests
{
    [Fact]
    public void RfmGroupShareIsShareOfCustomersAndEmptyWithoutCustomers()
    {
        var share = SalesMetrics.RfmGroupShare("rfm.loyal", "Постоянные", new CalcInput(3, "группа"), new CalcInput(12, "все"));
        var empty = SalesMetrics.RfmGroupShare("rfm.loyal", "Постоянные", new CalcInput(0, "группа"), new CalcInput(0, "все"));

        Assert.Equal(0.25m, share.Value);
        Assert.Equal(25m, share.DisplayValue);
        Assert.Null(empty.Value);
        Assert.Equal(MetricLabels.NoCustomers, empty.EmptyLabel);
    }

    [Fact]
    public void LtvAndBreakEven()
    {
        var margin = new CalcInput(0.4m, "маржа");
        var ltv = UnitEconomics.Ltv("ltv", new CalcInput(15_000, "средний чек"), margin, new CalcInput(3, "покупок"));
        var breakEven = UnitEconomics.BreakEvenSales(
            "tbu", new CalcInput(300_000, "постоянные расходы"), new CalcInput(90_000, "маркетинг"), new CalcInput(6_000, "прибыль с продажи"));

        Assert.Equal(18_000m, ltv.DisplayValue);
        Assert.Equal(65m, breakEven.DisplayValue);
    }

    [Fact]
    public void ProfitBeforeMarketingSumsSoldItemsWithoutWarning()
    {
        var profit = MarketingMetrics.ProfitBeforeMarketing("profit",
        [
            new SoldItem("Платье", 15_000, 9_000, 2, "мини-CRM"),
            new SoldItem("Футболка", 7_000, 4_900, 1, "мини-CRM"),
        ]);

        Assert.Equal(14_100m, profit.Value);
        Assert.Equal(2, profit.Inputs.Count);
        Assert.Empty(profit.Warnings);
    }

    [Fact]
    public void ConversionIsShareOfLeads()
    {
        var conversion = MarketingMetrics.Conversion("conv", new CalcInput(8, "продажи"), new CalcInput(40, "заявки"));

        Assert.Equal(0.2m, conversion.Value);
        Assert.Equal(20m, conversion.DisplayValue);
    }

    [Fact]
    public void EngagementRate()
    {
        var er = AudienceMetrics.EngagementRate("er",
            new CalcInput(900, "лайки"), new CalcInput(100, "комментарии"), new CalcInput(10, "посты"), new CalcInput(2_000, "подписчики"));

        Assert.Equal(5m, er.DisplayValue);
    }

    [Fact]
    public void DivisionByZeroGivesNullWithLabel()
    {
        Assert.Equal(MetricLabels.NoLeads, MarketingMetrics.Cpl("cpl", new CalcInput(10_000, "e"), new CalcInput(0, "c")).EmptyLabel);
        Assert.Equal(MetricLabels.NoPrice, UnitEconomics.Margin("m", new CalcInput(0, "p"), new CalcInput(0, "c")).EmptyLabel);
        Assert.Equal(MetricLabels.NoSpend, MarketingMetrics.Romi("r", new CalcInput(5_000, "p"), new CalcInput(0, "e")).EmptyLabel);
        Assert.Equal(MetricLabels.NoFollowers, AudienceMetrics.EngagementRate("er",
            new CalcInput(1, "l"), new CalcInput(1, "c"), new CalcInput(1, "p"), new CalcInput(0, "f")).EmptyLabel);

        var cpa = MarketingMetrics.Cpa("cpa", new CalcInput(10_000, "e"), new CalcInput(0, "c"));
        Assert.Null(cpa.Value);
        Assert.Null(cpa.DisplayValue);
    }

    [Fact]
    public void MissingInputPropagatesAsNoData()
    {
        var margin = UnitEconomics.Margin("m", new CalcInput(0, "цена"), new CalcInput(0, "затраты"));
        var profit = UnitEconomics.ProfitPerSale("p", new CalcInput(15_000, "чек"), margin.AsInput("маржа"));

        Assert.Null(profit.Value);
        Assert.Equal(MetricLabels.NoData, profit.EmptyLabel);
    }

    [Theory]
    [InlineData(1_111.11, 1_111)]
    [InlineData(1_451.5, 1_452)]
    [InlineData(-12_000.4, -12_000)]
    public void MoneyIsRoundedToWholeTengeOnlyForDisplay(double raw, int expected)
    {
        var value = (decimal)raw;
        var metric = MarketingMetrics.ResultAfterMarketing("r", new CalcInput(value, "p"), new CalcInput(0, "e"));

        Assert.Equal(value, metric.Value);
        Assert.Equal(expected, metric.DisplayValue);
    }
}
