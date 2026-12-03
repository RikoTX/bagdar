using Bagdar.Agent.CustomerReply;
using Bagdar.Agent.SellerHints;
using Bagdar.Domain.Conversations;

namespace Bagdar.Api.Tests;

/// <summary>Передача продавцу и подсказки (6.4): причина передачи, ситуации, поля только из базы, запреты агента.</summary>
public class SellerHintsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static readonly ReplyContext Shop = new(
        "Магазин одежды",
        "Formal",
        ["ru", "kk"],
        [new Fact("product:dress-m", "Платье, M — 15 000 ₸, в наличии")],
        HasActivePromotions: false,
        [new HistoryItem(true, "Сколько стоит платье M?")]);

    [Fact]
    public void PriceHintTakesPriceFromCatalog()
    {
        var hint = SalesHints.Build(SalesSituation.PriceAsked, new HintFacts("Платье, M", 15_000));

        Assert.Equal("Спросили цену", hint.Title);
        var phrase = Assert.Single(hint.Phrases);
        Assert.Equal("Цена [сумма]. Для какого случая подбираете?", phrase.Template);
        Assert.Equal("15 000 ₸", Assert.Single(phrase.Fields).Value!.Replace(' ', ' ').Replace(' ', ' '));
        Assert.DoesNotContain("[сумма]", phrase.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void FieldWithoutDataStaysEmpty()
    {
        // FR-406: адреса клиента в базе нет, цены нет — поле остаётся пустым, а не выдумывается
        var hint = SalesHints.Build(SalesSituation.ReadyToBuy, new HintFacts(null, null));

        var phrase = Assert.Single(hint.Phrases);
        Assert.All(phrase.Fields, f => Assert.Null(f.Value));
        Assert.Equal(["товар", "сумма", "адрес"], phrase.Fields.Select(f => f.Name));
        Assert.Equal(phrase.Template, phrase.Text);
    }

    [Fact]
    public void ReadyToBuyFillsProductAndPriceButNotAddress()
    {
        var phrase = Assert.Single(SalesHints.Build(SalesSituation.ReadyToBuy, new HintFacts("Платье, M", 15_000)).Phrases);

        Assert.StartsWith("Проверим заказ: Платье, M, 15", phrase.Text, StringComparison.Ordinal);
        Assert.Contains("[адрес]", phrase.Text, StringComparison.Ordinal);
        Assert.Null(phrase.Fields.Single(f => f.Name == "адрес").Value);
    }

    [Fact]
    public void AllFiveSituationsHaveAdviceAndPhrase()
    {
        Assert.Equal(5, SalesHints.Situations.Count);
        foreach (var situation in SalesHints.Situations)
        {
            var hint = SalesHints.Build(situation, new HintFacts(null, null));
            Assert.False(string.IsNullOrWhiteSpace(hint.Advice));
            Assert.InRange(hint.Phrases.Count, 1, 2);

            // FR-407: в фразах нет скидок, остатков и чисел, которых нет в базе
            Assert.All(hint.Phrases, p => Assert.Empty(CustomerReplyAgent.Numbers(p.Text)));
            Assert.All(hint.Phrases, p => Assert.DoesNotContain("скидк", p.Text, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Theory]
    [InlineData(true, true, 1, 5, true)]
    [InlineData(true, true, 1, 3, false)]
    [InlineData(true, true, 2, 5, false)]
    [InlineData(true, false, 1, 5, false)]
    [InlineData(false, true, 1, 5, false)]
    public void SilentNeedsTimeOneBusinessMessageAndOpenWindow(bool lastWordIsBusiness, bool windowOpen, int businessMessages, int hoursAgo, bool silent)
    {
        Assert.Equal(
            silent,
            SalesHints.IsSilent(Now.AddHours(-hoursAgo), businessMessages, lastWordIsBusiness, windowOpen, Now, TimeSpan.FromHours(4)));
    }

    [Fact]
    public void NextStepExistsForEveryHandoffKind()
    {
        foreach (var kind in Enum.GetValues<HandoffKind>())
        {
            Assert.False(string.IsNullOrWhiteSpace(SalesHints.NextStep(kind)));
        }

        Assert.Contains("кризисном центре", SalesHints.NextStep(HandoffKind.Complaint), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Позовите менеджера", true)]
    [InlineData("МЕНЕДЖЕР", true)]
    [InlineData("менеджермен сөйлескім келеді", true)]
    [InlineData("Сколько стоит платье?", false)]
    [InlineData("отмена, менеджер не нужен, нужен ИИ", false)]
    [InlineData("можно без менеджера?", false)]
    [InlineData("менеджер керек емес", false)]
    public void WordManagerCallsHuman(string text, bool asks)
    {
        Assert.Equal(asks, CustomerReplyAgent.AsksForManager(text));
    }

    [Fact]
    public void AgentSituationAndHandoffKindAreParsed()
    {
        var check = CustomerReplyAgent.Check(Answer("Цена платья 15 000 ₸", situation: "price"), Shop);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
        Assert.Equal(SalesSituation.PriceAsked, check.Reply!.Situation);
        Assert.Null(check.Reply.HandoffKind);
    }

    [Fact]
    public void ComplaintIsHandedOffWithKind()
    {
        var check = CustomerReplyAgent.Check(Answer("Передаю ваш вопрос менеджеру", scope: "needs_human", handoffKind: "complaint"), Shop);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
        Assert.True(check.Reply!.Handoff);
        Assert.Equal(HandoffKind.Complaint, check.Reply.HandoffKind);
    }

    [Fact]
    public void MissingDataWinsOverModelKind()
    {
        var check = CustomerReplyAgent.Check(Answer(string.Empty, missing: ["цена пальто"], handoffKind: "other"), Shop);

        Assert.Equal(HandoffKind.MissingData, check.Reply!.HandoffKind);
    }

    [Fact]
    public void NeedsHumanWithoutKindIsOther()
    {
        var check = CustomerReplyAgent.Check(Answer("Передаю менеджеру", scope: "needs_human"), Shop);

        Assert.Equal(HandoffKind.Other, check.Reply!.HandoffKind);
    }

    [Theory]
    [InlineData("Успейте купить платье")]
    [InlineData("Платье осталось всего в одном размере")]
    [InlineData("Это последний размер M")]
    public void InventedUrgencyIsRejected(string text)
    {
        // FR-407: агент не торопит клиента и не называет остатки, которых нет в базе
        var check = CustomerReplyAgent.Check(Answer(text), Shop);

        Assert.False(check.Passed);
        Assert.Contains(check.Errors, e => e.Contains("торопит", StringComparison.Ordinal));
    }

    [Fact]
    public void UrgencyFromBusinessDataIsAllowed()
    {
        var context = Shop with { Facts = [.. Shop.Facts, new Fact("promotion:p1", "Акция «Выходные»: только сегодня бесплатная доставка")], HasActivePromotions = true };

        Assert.True(CustomerReplyAgent.Check(Answer("Только сегодня бесплатная доставка", sources: ["promotion:p1"]), context).Passed);
    }

    private static string Answer(
        string text,
        string scope = "in_scope",
        string[]? sources = null,
        string[]? missing = null,
        string? situation = null,
        string? handoffKind = null) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            scope,
            topic = "info",
            language = "ru",
            reply_text = text,
            lead = new { status = "warm", reason = "Спрашивает цену", need = "Платье M" },
            handoff = scope == "needs_human",
            handoff_reason = (string?)null,
            handoff_kind = handoffKind,
            situation,
            sources = sources ?? [],
            missing_data = missing ?? [],
        });
}
