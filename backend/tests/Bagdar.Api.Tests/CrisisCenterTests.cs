using Bagdar.Domain.Agent;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Members;

namespace Bagdar.Api.Tests;

/// <summary>Кризисный центр (6.13): шаги и сроки, шаблоны только из фактов карточки, проверка перед утверждением, утечка данных.</summary>
public class CrisisCenterTests
{
    // Фиксированный UTC+5: тест не зависит от базы часовых поясов ОС (в Windows у Asia/Almaty бывает старое смещение +6)
    private static readonly TimeZoneInfo Almaty = TimeZoneInfo.CreateCustomTimeZone("utc+5", TimeSpan.FromHours(5), "UTC+5", "UTC+5");

    private static Incident FullCard() => new()
    {
        Title = "Опоздала доставка",
        Status = IncidentStatus.Open,
        What = "заказы за 2 декабря доставили на день позже",
        Contact = "WhatsApp +7 700 000 00 00",
        ActionsTaken = "сменили службу доставки",
        Remedy = "бесплатная доставка следующего заказа",
        Measures = "проверяем каждую отправку в день заказа",
        Evidence = "накладные курьерской службы",
        NextUpdateAt = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void StatementIsProposedAndNothingIsSent()
    {
        // AC-06: заявление создаёт action_request proposed, ничего не отправлено
        var incident = FullCard();

        var action = CrisisRules.ProposeStatement(incident, StatementTemplate.UnderReview, Almaty);

        Assert.Equal(ActionType.CrisisStatement, action.Type);
        Assert.Equal(ActionStatus.Proposed, action.Status);
        Assert.Equal(incident.Id, action.IncidentId);
        Assert.Null(action.ConversationId);
        Assert.Null(action.FinalText);
        Assert.Null(action.ExecutedAt);
        Assert.Null(action.DecidedByUserId);
    }

    [Theory]
    [InlineData(BusinessRole.Owner, true)]
    [InlineData(BusinessRole.Manager, false)]
    [InlineData(BusinessRole.Marketer, false)]
    [InlineData(BusinessRole.Targetologist, false)]
    [InlineData(BusinessRole.Seller, false)]
    public void OnlyOwnerApprovesStatement(BusinessRole role, bool allowed)
    {
        // AC-06: утверждает только владелец
        Assert.Equal(allowed, CrisisRules.MayApprove(role));
    }

    [Fact]
    public void EmptyContactIsPlaceholderUnfilled()
    {
        // AC-07: заявление с пустым [контакт] → placeholder_unfilled
        var incident = FullCard();
        incident.Contact = null;

        var action = CrisisRules.ProposeStatement(incident, StatementTemplate.UnderReview, Almaty);

        Assert.Contains("[контакт]", action.DraftText, StringComparison.Ordinal);
        Assert.Equal(["[контакт]"], CrisisRules.UnfilledPlaceholders(action.DraftText));
        Assert.Equal(StatementProblem.PlaceholderUnfilled, CrisisRules.Check(StatementTemplate.UnderReview, action.DraftText));
    }

    [Fact]
    public void FilledUnderReviewPassesWithUpdateTimeInBusinessZone()
    {
        var action = CrisisRules.ProposeStatement(FullCard(), StatementTemplate.UnderReview, Almaty);

        Assert.Empty(CrisisRules.UnfilledPlaceholders(action.DraftText));
        Assert.Equal(StatementProblem.None, CrisisRules.Check(StatementTemplate.UnderReview, action.DraftText));
        Assert.Contains("заказы за 2 декабря доставили на день позже", action.DraftText, StringComparison.Ordinal);

        // 10:00 UTC — 15:00 в Алматы (UTC+5)
        Assert.Contains("3 декабря 2026", action.DraftText, StringComparison.Ordinal);
        Assert.Contains("15:00", action.DraftText, StringComparison.Ordinal);
    }

    [Fact]
    public void FaultConfirmedUsesOnlyCardFacts()
    {
        var text = CrisisRules.ProposeStatement(FullCard(), StatementTemplate.FaultConfirmed, Almaty).DraftText;

        Assert.Equal(StatementProblem.None, CrisisRules.Check(StatementTemplate.FaultConfirmed, text));
        Assert.Contains("бесплатная доставка следующего заказа", text, StringComparison.Ordinal);
        Assert.Contains("сменили службу доставки", text, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyRemedyIsNotInvented()
    {
        // FR-1307: компенсацию агент не обещает — без решения в карточке поле остаётся пустым
        var incident = FullCard();
        incident.Remedy = "  ";

        var text = CrisisRules.ProposeStatement(incident, StatementTemplate.FaultConfirmed, Almaty).DraftText;

        Assert.Equal(["[решение для пострадавших]"], CrisisRules.UnfilledPlaceholders(text));
    }

    [Fact]
    public void RefutationWithApologyIsMixed()
    {
        // FR-1306: опровержение и извинение за одно и то же смешивать нельзя
        var text = CrisisRules.ProposeStatement(FullCard(), StatementTemplate.Refuted, Almaty).DraftText
            + " Приносим извинения за неудобства.";

        Assert.Equal(StatementProblem.MixedStrategy, CrisisRules.Check(StatementTemplate.Refuted, text));
    }

    [Fact]
    public void ApologyWithDenialIsMixed()
    {
        var text = CrisisRules.ProposeStatement(FullCard(), StatementTemplate.FaultConfirmed, Almaty).DraftText
            + " При этом слухи о массовых задержках — неправда.";

        Assert.Equal(StatementProblem.MixedStrategy, CrisisRules.Check(StatementTemplate.FaultConfirmed, text));
    }

    [Fact]
    public void PlainRefutationPasses()
    {
        var text = CrisisRules.ProposeStatement(FullCard(), StatementTemplate.Refuted, Almaty).DraftText;

        Assert.Equal(StatementProblem.None, CrisisRules.Check(StatementTemplate.Refuted, text));
    }

    [Fact]
    public void TenStepsWithDeadlinesFromOpening()
    {
        // FR-1303: сроки шагов от момента открытия
        var opened = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

        Assert.Equal(Enumerable.Range(1, 10), CrisisRules.Steps.Select(s => s.Number));
        Assert.Equal(opened, CrisisRules.StepDueAt(1, opened));
        Assert.Equal(opened.AddMinutes(30), CrisisRules.StepDueAt(3, opened));
        Assert.Null(CrisisRules.StepDueAt(4, opened));
        Assert.Equal(opened.AddHours(1), CrisisRules.StepDueAt(5, opened));
        Assert.Equal(opened.AddHours(24), CrisisRules.StepDueAt(6, opened));
        Assert.Equal(opened.AddDays(30), CrisisRules.StepDueAt(9, opened));
        Assert.Null(CrisisRules.StepDueAt(10, opened));
    }

    [Fact]
    public void BreachOnWeekdayIsDueNextDay()
    {
        // FR-1308: среда 12:00 в Алматы → четверг 12:00
        var detected = new DateTimeOffset(2026, 12, 2, 7, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 12, 3, 7, 0, 0, TimeSpan.Zero), CrisisRules.AuthorityNotifyDueAt(detected, Almaty));
    }

    [Fact]
    public void BreachOnFridaySkipsWeekend()
    {
        // Пятница 4 декабря 2026, 18:00 в Алматы → понедельник 7 декабря, 18:00
        var detected = new DateTimeOffset(2026, 12, 4, 13, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero), CrisisRules.AuthorityNotifyDueAt(detected, Almaty));
    }

    [Fact]
    public void EveryFaultTypeHasStrategy()
    {
        // FR-1304: у каждого типа вины — стратегия и шаблон
        Assert.Equal(Enum.GetValues<FaultType>().Order(), CrisisRules.Strategies.Select(s => s.FaultType).Order());
        Assert.Equal(StatementTemplate.Refuted, CrisisRules.Strategies.Single(s => s.FaultType == FaultType.Rumor).RecommendedTemplate);
        Assert.Equal(StatementTemplate.FaultConfirmed, CrisisRules.Strategies.Single(s => s.FaultType == FaultType.OurFault).RecommendedTemplate);
    }
}
