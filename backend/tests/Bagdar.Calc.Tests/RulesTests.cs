using Bagdar.Calc.Rules;

namespace Bagdar.Calc.Tests;

/// <summary>Правила раздела 8.3 на контрольных примерах 8.4 и граничных случаях.</summary>
public class RulesTests
{
    private const decimal ProfitPerSale = 6_000;

    // Пороги «предлагается» из ТЗ. В продукте приходят из настроек бизнеса.
    private static readonly RfmSettings Rfm = new(ActiveMaxDays: 60, LoyalMinPurchases: 3, LapsingAfterDays: 90);
    private static readonly PublicationRuleSettings Publication = new(MinSales: 3, StopCycles: 3, ScaleCycles: 2, MinLeadsPer1000Views: null);

    private static readonly PublicationCycle ReelA = new(Spend: 60_000, Leads: 40, Sales: 8, Views: null);
    private static readonly PublicationCycle ReelB = new(Spend: 20_000, Leads: 18, Sales: 6, Views: null);
    private static readonly PublicationCycle PostC = new(Spend: 10_000, Leads: 4, Sales: 0, Views: null);

    [Theory]
    [InlineData(10, 5, 85_000, RfmGroup.Loyal)]
    [InlineData(25, 1, 15_000, RfmGroup.New)]
    [InlineData(150, 4, 60_000, RfmGroup.Lapsing)]
    [InlineData(70, 1, 15_000, RfmGroup.Other)]
    [InlineData(30, 2, 30_000, RfmGroup.Other)]
    public void RfmGroupsFollowRulesInOrder(int recency, int frequency, int monetary, RfmGroup expected)
    {
        var result = RfmRules.Classify(new RfmCustomer(recency, frequency, monetary), Rfm);

        Assert.Equal(expected, result.Group);
        Assert.Equal(expected == RfmGroup.Other, result.Suggestion is null);
    }

    [Theory]
    [InlineData(2, 2, 2, 1, 2, 9, PartnerDecision.Propose)]
    [InlineData(2, 2, 2, 1, 1, 8, PartnerDecision.Propose)]
    [InlineData(2, 0, 2, 2, 1, 7, PartnerDecision.Exclude)]
    [InlineData(1, 1, 1, 1, 1, 5, PartnerDecision.Check)]
    [InlineData(1, 1, 1, 1, 0, 4, PartnerDecision.Skip)]
    [InlineData(2, 0, 2, 2, 2, 8, PartnerDecision.Exclude)]
    public void PartnerDecisionBySum(int audience, int notCompetitor, int city, int engagement, int reputation, int total, PartnerDecision expected)
    {
        var result = PartnerRules.Evaluate(new PartnerScores(audience, notCompetitor, city, engagement, reputation));

        Assert.Equal(total, result.Total);
        Assert.Equal(expected, result.Decision);
    }

    [Fact]
    public void PartnerScoreAboveTwoIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PartnerRules.Evaluate(new PartnerScores(3, 2, 2, 2, 2)));

    [Fact]
    public void ReelBAfterFirstCycleIsRepeatAndCheck()
    {
        var decision = PublicationRules.Decide([ReelB], ProfitPerSale, null, Publication);

        Assert.Equal(PublicationRules.RuleScale, decision.RuleCode);
        Assert.Equal(PublicationDecisionKind.RepeatAndCheck, decision.Kind);
    }

    [Fact]
    public void ReelAAfterFirstCycleIsObserve()
    {
        var decision = PublicationRules.Decide([ReelA], ProfitPerSale, null, Publication);

        Assert.Null(decision.RuleCode);
        Assert.Equal(PublicationDecisionKind.Observe, decision.Kind);
    }

    [Fact]
    public void PostCIsNotEnoughData()
    {
        var decision = PublicationRules.Decide([PostC], ProfitPerSale, null, Publication);

        Assert.Equal(PublicationRules.RuleNoData, decision.RuleCode);
        Assert.Equal(PublicationDecisionKind.NotEnoughData, decision.Kind);
    }

    [Fact]
    public void ReelBRepeatedIsScale()
    {
        var decision = PublicationRules.Decide([ReelB, ReelB], ProfitPerSale, null, Publication);

        Assert.Equal(PublicationDecisionKind.Scale, decision.Kind);
    }

    [Fact]
    public void ReelAThreeCyclesInRowIsStop()
    {
        Assert.Equal(PublicationDecisionKind.Observe, PublicationRules.Decide([ReelA, ReelA], ProfitPerSale, null, Publication).Kind);

        var decision = PublicationRules.Decide([ReelA, ReelA, ReelA], ProfitPerSale, null, Publication);

        Assert.Equal(PublicationRules.RuleStop, decision.RuleCode);
        Assert.Equal(PublicationDecisionKind.Stop, decision.Kind);
    }

    [Fact]
    public void StreakBreaksOnCycleWithoutEnoughSales()
    {
        var decision = PublicationRules.Decide([ReelA, PostC, ReelA, ReelA], ProfitPerSale, null, Publication);

        Assert.Equal(PublicationDecisionKind.Observe, decision.Kind);
    }

    [Fact]
    public void RepeatBuyersCompareCpaWithLtv()
    {
        var decision = PublicationRules.Decide([ReelA, ReelA, ReelA], ProfitPerSale, ltv: 18_000, Publication);

        Assert.NotEqual(PublicationDecisionKind.Stop, decision.Kind);
        Assert.Contains(PublicationRules.LtvCoversWarning, decision.Warnings);
    }

    [Fact]
    public void ManyViewsFewLeadsIsFix()
    {
        var settings = Publication with { MinLeadsPer1000Views = 5 };
        var cycle = new PublicationCycle(Spend: 60_000, Leads: 40, Sales: 8, Views: 20_000);

        var decision = PublicationRules.Decide([cycle], ProfitPerSale, null, settings);

        Assert.Equal(PublicationRules.RuleFix, decision.RuleCode);
        Assert.Equal(PublicationDecisionKind.Fix, decision.Kind);
    }
}
