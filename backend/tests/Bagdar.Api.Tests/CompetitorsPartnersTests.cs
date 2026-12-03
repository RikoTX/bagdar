using Bagdar.Agent.Analysis;
using Bagdar.Agent.Market;
using Bagdar.Api.Analyses;
using Bagdar.Api.Contracts;
using Bagdar.Api.Market;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Market;

namespace Bagdar.Api.Tests;

/// <summary>Конкуренты (FR-701–FR-706) и партнёры (FR-801–FR-804): проверки ввода, выводов ИИ и решений кода.</summary>
public class CompetitorsPartnersTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    }

    private static Competitor Row(string name, bool self, int followers, string delivery) => new()
    {
        Name = name,
        IsSelf = self,
        Values =
        [
            new CompetitorValue { Criterion = CompetitorCriterion.Followers, Number = followers, Source = DataSource.PublicPage, CheckedOn = Today },
            new CompetitorValue { Criterion = CompetitorCriterion.Delivery, Text = delivery, Source = DataSource.MysteryShopper, CheckedOn = Today },
        ],
    };

    private static InsightsTask CompetitorsTask() => CompetitorsTool.BuildInsights(
        [Row("Мы", true, 1200, "1 день"), Row("Альфа", false, 5400, "3 дня"), Row("Бета", false, 800, "2 дня"), Row("Гамма", false, 3000, "нет доставки")],
        Enum.GetValues<CompetitorCriterion>());

    private static string Insights(string kind, string text, string refs) =>
        $$"""{ "insights": [ { "kind": "{{kind}}", "text": "{{text}}", "refs": [{{refs}}] } ] }""";

    [Fact]
    public void CompetitorsDataShowsEveryCompanyAndCriterion()
    {
        var task = CompetitorsTask();

        Assert.Contains("[followers]", task.Data, StringComparison.Ordinal);
        Assert.Contains("Наш бизнес (Мы): 1", task.Data, StringComparison.Ordinal);
        Assert.Contains("Альфа: 5", task.Data, StringComparison.Ordinal);
        Assert.Contains("нет данных", task.Data, StringComparison.Ordinal);
        Assert.Equal(["strength", "weakness", "free_position"], task.Kinds.Select(k => k.Id));
        Assert.Equal(Enum.GetValues<CompetitorCriterion>().Length, task.Refs.Count);
    }

    [Fact]
    public void GroundedCompetitorInsightPasses()
    {
        var output = """
            { "insights": [
              { "kind": "strength", "text": "Доставка за 1 день быстрее, чем у Альфы с её 3 днями", "refs": ["delivery"] },
              { "kind": "weakness", "text": "У Альфы 5 400 подписчиков, у нас 1 200", "refs": ["followers"] },
              { "kind": "free_position", "text": "Никто не показывает быстрый ответ — эту позицию можно занять", "refs": ["responseMinutes"] }
            ] }
            """;

        var check = AnalysisInsights.Check(output, CompetitorsTask());

        Assert.True(check.Passed, string.Join("; ", check.Errors));
    }

    [Theory]
    [InlineData("У Альфы выручка выше нашей")]
    [InlineData("Прибыль Беты растёт")]
    [InlineData("Продажи Гаммы падают")]
    public void InsightAboutCompetitorMoneyIsRejected(string text)
    {
        // FR-706: ИИ не придумывает продажи и прибыль конкурентов
        var check = AnalysisInsights.Check(Insights("weakness", text, "\"followers\""), CompetitorsTask());

        Assert.Contains(check.Errors, e => e.Contains("продажах, выручке и прибыли", StringComparison.Ordinal));
    }

    [Fact]
    public void InventedNumberOrUnknownCriterionIsRejected()
    {
        var invented = AnalysisInsights.Check(Insights("weakness", "У Альфы 9 999 подписчиков", "\"followers\""), CompetitorsTask());
        var unknownRef = AnalysisInsights.Check(Insights("strength", "Мы быстрее отвечаем", "\"revenue\""), CompetitorsTask());

        Assert.Contains(invented.Errors, e => e.Contains("числа, которых нет", StringComparison.Ordinal));
        Assert.Contains(unknownRef.Errors, e => e.Contains("revenue", StringComparison.Ordinal));
    }

    [Fact]
    public void CompetitorValueNeedsSourceDateAndProperType()
    {
        // FR-704: у каждого значения источник и дата проверки; дата не в будущем
        var validator = new CompetitorRequestValidator(new FixedTime());
        CompetitorRequest Request(params CompetitorValueDto[] values) => new("Альфа", null, values);

        Assert.True(validator.Validate(Request(new CompetitorValueDto(CompetitorCriterion.Followers, 5400, null, DataSource.PublicPage, Today))).IsValid);
        Assert.False(validator.Validate(Request(new CompetitorValueDto(CompetitorCriterion.Followers, 5400, null, DataSource.PublicPage, Today.AddDays(5)))).IsValid);
        Assert.False(validator.Validate(Request(new CompetitorValueDto(CompetitorCriterion.Followers, null, "много", DataSource.PublicPage, Today))).IsValid);
        Assert.False(validator.Validate(Request(new CompetitorValueDto(CompetitorCriterion.EngagementRate, 140, null, DataSource.Api, Today))).IsValid);
        Assert.False(validator.Validate(Request(new CompetitorValueDto(CompetitorCriterion.Delivery, null, "", DataSource.Manual, Today))).IsValid);
        Assert.False(validator.Validate(Request(
            new CompetitorValueDto(CompetitorCriterion.Delivery, null, "1 день", DataSource.Manual, Today),
            new CompetitorValueDto(CompetitorCriterion.Delivery, null, "2 дня", DataSource.Manual, Today))).IsValid);
    }

    private static Partner Partner(int? shared, int notCompetitor, int city = 2, int engagement = 2, int reputation = 2) => new()
    {
        Name = "Кафе",
        SharedAudience = shared,
        NotCompetitor = notCompetitor,
        SameCity = city,
        Engagement = engagement,
        Reputation = reputation,
    };

    [Fact]
    public void DirectCompetitorIsExcludedEvenWithoutSharedAudience()
    {
        // FR-802: прямой конкурент исключается при любой сумме
        Assert.Equal((null, PartnerDecision.Exclude), MarketService.Evaluate(Partner(null, 0)));
        Assert.Equal(PartnerDecision.Exclude, MarketService.Evaluate(Partner(2, 0)).Decision);
    }

    [Fact]
    public void NoDecisionUntilSpecialistRatesSharedAudience()
    {
        // FR-803: общую аудиторию оценивает специалист, без неё решения нет
        Assert.Equal((null, null), MarketService.Evaluate(Partner(null, 2)));
    }

    [Theory]
    [InlineData(2, 2, 2, 2, 2, 10, PartnerDecision.Propose)]
    [InlineData(1, 2, 1, 1, 1, 6, PartnerDecision.Check)]
    [InlineData(0, 2, 1, 0, 1, 4, PartnerDecision.Skip)]
    public void TotalAndDecisionComeFromCode(int shared, int notCompetitor, int city, int engagement, int reputation, int total, PartnerDecision decision)
    {
        // FR-801, FR-802: пять критериев 0–2, итог из 10, решение по правилу 8.3
        Assert.Equal((total, decision), MarketService.Evaluate(Partner(shared, notCompetitor, city, engagement, reputation)));
    }

    [Fact]
    public void PartnerScoresOutsideZeroToTwoAreRejected()
    {
        var validator = new PartnerRequestValidator();

        Assert.True(validator.Validate(new PartnerRequest("Кафе", null, null, null, null, 2, 1, 0, 2, null)).IsValid);
        Assert.False(validator.Validate(new PartnerRequest("Кафе", null, null, null, 3, 2, 1, 0, 2, null)).IsValid);
        Assert.False(validator.Validate(new PartnerRequest("Кафе", null, null, null, null, 2, -1, 0, 2, null)).IsValid);
    }

    private static readonly PartnerContext Context = new(
        "Магазин",
        ["Название: Магазин", "Товар: Платье — 12 000 ₸"],
        false,
        ["Название: Кафе у дома", "Город: Алматы"]);

    private static string Proposal(int score, string text) =>
        $$"""{ "shared_audience": {{score}}, "reason": "Мамы с детьми в одном районе", "proposal_text": "{{text}}" }""";

    [Fact]
    public void GroundedPartnerProposalPasses()
    {
        var (value, errors) = PartnerProposalAgent.Check(Proposal(1, "Предлагаем совместный пост: платье за 12 000 ₸ и ваш десерт"), Context);

        Assert.Empty(errors);
        Assert.NotNull(value);
        Assert.Equal(1, value.SharedAudience);
    }

    [Theory]
    [InlineData(3, "Предлагаем совместный пост")]
    [InlineData(1, "Дадим 500 клиентов в месяц")]
    [InlineData(1, "Скидка для ваших гостей")]
    [InlineData(1, "Здравствуйте, [имя], предлагаем пост")]
    public void PartnerProposalBreakingRulesIsRejected(int score, string text)
    {
        // FR-803, FR-804: оценка 0–2, числа только из данных, без скидок без акций, без пустых мест
        var (value, errors) = PartnerProposalAgent.Check(Proposal(score, text), Context);

        Assert.Null(value);
        Assert.NotEmpty(errors);
    }
}
