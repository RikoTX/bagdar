using System.Text.RegularExpressions;
using Bagdar.Agent.Analysis;
using Bagdar.Api.Sales;

namespace Bagdar.Api.Tests;

/// <summary>Аудитория и сегменты (FR-901, FR-902): у боли, возражения и портрета 2–3 цитаты, у предложения — одна RFM-группа.</summary>
public class SegmentsTests
{
    private static InsightsTask Task() => new(
        "Опиши аудиторию",
        [new InsightKind("pain", "Боли", "боль"), new InsightKind("offer", "Что предложить группе", "предложение")],
        [
            new InsightRef("quote.1", "«Долго ждать доставку»"),
            new InsightRef("quote.2", "«Доставка 5 дней — долго»"),
            new InsightRef("quote.3", "«Когда привезёте»"),
            new InsightRef("quote.4", "«Курьер опоздал»"),
            new InsightRef("rfm.lapsing", "RFM: Уходящие"),
            new InsightRef("rfm.loyal", "RFM: Постоянные"),
        ],
        "[quote.1] Долго ждать доставку\n[quote.2] Доставка 5 дней — долго\n[quote.3] Когда привезёте\n[quote.4] Курьер опоздал\n[rfm.lapsing] клиентов 4",
        1,
        5,
        [],
        [(new Regex(@"\[CLIENT_\d+\]"), "метка обезличивания")],
        [new RefRule("pain", "quote.", 2, 3, "цитаты"), new RefRule("offer", "rfm.", 1, 1, "RFM-группа")]);

    private static InsightsCheck Check(string json) => AnalysisInsights.Check(json, Task());

    [Fact]
    public void PainWithTwoQuotesAndOfferWithOneGroupPass()
    {
        var check = Check("""
            { "insights": [
              { "kind": "pain", "text": "Клиентам долго ждать доставку", "refs": ["quote.1", "quote.2"] },
              { "kind": "offer", "text": "Уходящим напомнить о себе", "refs": ["rfm.lapsing"] }
            ] }
            """);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
    }

    [Theory]
    [InlineData("""["quote.1"]""")]
    [InlineData("""["quote.1", "quote.2", "quote.3", "quote.4"]""")]
    [InlineData("""["rfm.lapsing"]""")]
    public void PainNeedsTwoToThreeQuotes(string refs)
    {
        var check = Check($$"""{ "insights": [ { "kind": "pain", "text": "Долго ждать доставку", "refs": {{refs}} } ] }""");

        Assert.False(check.Passed);
        Assert.Contains(check.Errors, e => e.Contains("quote.", StringComparison.Ordinal));
    }

    [Fact]
    public void OfferForTwoGroupsAtOnceFails()
    {
        var check = Check("""{ "insights": [ { "kind": "offer", "text": "Напомнить о себе", "refs": ["rfm.lapsing", "rfm.loyal"] } ] }""");

        Assert.False(check.Passed);
    }

    [Fact]
    public void QuoteThatDoesNotExistFails()
    {
        var check = Check("""{ "insights": [ { "kind": "pain", "text": "Долго ждать", "refs": ["quote.1", "quote.9"] } ] }""");

        Assert.Contains(check.Errors, e => e.Contains("quote.9", StringComparison.Ordinal));
    }

    [Fact]
    public void AnonymizationLabelInTextFails()
    {
        var check = Check("""{ "insights": [ { "kind": "pain", "text": "[CLIENT_1] ждёт доставку", "refs": ["quote.1", "quote.2"] } ] }""");

        Assert.Contains(check.Errors, e => e.Contains("метка обезличивания", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(90, true)]
    [InlineData(365, true)]
    [InlineData(7, false)]
    public void PeriodIsOneOfAllowed(int days, bool valid) =>
        Assert.Equal(valid, new SegmentsParametersValidator().Validate(new SegmentsParameters(days)).IsValid);
}
