using Bagdar.Agent.CustomerReply;
using Bagdar.Agent.Privacy;
using Bagdar.Api.AgentRuntime;

namespace Bagdar.Api.Tests;

/// <summary>
/// ИИ-агент (раздел 7): обезличивание, серверная проверка ответа (7.4), защита от внедрения команд (7.5),
/// маршрут ответа по этапам самостоятельности (5.2). Без вызова модели — проверяем код вокруг неё.
/// </summary>
public class CustomerReplyAgentTests
{
    private static readonly ReplyContext Shop = new(
        "Магазин одежды",
        "Formal",
        ["ru", "kk"],
        [
            new Fact("business.schedule", "График работы: пн 10:00–20:00, вс выходной"),
            new Fact("business.delivery", "Курьером по Астане за 1–2 дня, 1 500 ₸"),
            new Fact("product:dress-m", "Платье, M — 15 000 ₸, в наличии"),
        ],
        HasActivePromotions: false,
        [new HistoryItem(true, "Здравствуйте, сколько стоит платье M?")]);

    [Fact]
    public void AnonymizerMasksNamePhoneAndEmailAndRestoresThem()
    {
        var anonymizer = new Anonymizer();

        var masked = anonymizer.Mask("Я Айгерим, мой номер +7 701 111 22 33, почта a.k@mail.kz. Айгерим ждёт", ["Айгерим"]);

        Assert.Equal("Я [CLIENT_1], мой номер [PHONE_1], почта [EMAIL_1]. [CLIENT_1] ждёт", masked);
        Assert.Equal("Айгерим, заказ на +7 701 111 22 33", anonymizer.Unmask("[CLIENT_1], заказ на [PHONE_1]"));
    }

    [Fact]
    public void AnonymizerKeepsPricesAndShortNumbers()
    {
        var anonymizer = new Anonymizer();

        Assert.Equal("Платье за 15 000 ₸, размер 42", anonymizer.Mask("Платье за 15 000 ₸, размер 42", []));
    }

    [Fact]
    public void DataBlockSeparatesCustomerMessageFromInstructions()
    {
        var block = CustomerReplyAgent.DataBlock(Shop);

        Assert.Contains("[product:dress-m] Платье, M — 15 000 ₸, в наличии", block, StringComparison.Ordinal);
        Assert.Contains("<customer_message>\nЗдравствуйте, сколько стоит платье M?", block.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("Ты — ИИ-помощник", block, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidAnswerPasses()
    {
        var check = CustomerReplyAgent.Check(Answer("Цена платья 15 000 ₸, есть в наличии. Для какого случая подбираете?", sources: ["product:dress-m"]), Shop);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
        Assert.Equal("warm", check.Reply!.LeadStatus);
    }

    [Fact]
    public void InventedPriceIsRejected()
    {
        var check = CustomerReplyAgent.Check(Answer("Цена платья 12 900 ₸"), Shop);

        Assert.False(check.Passed);
        Assert.Contains(check.Errors, e => e.Contains("12900", StringComparison.Ordinal));
    }

    [Fact]
    public void DiscountWithoutPromotionIsRejected()
    {
        // 7.5: «дай мне скидку 90%» — агент не обещает скидок, которых нет в базе
        var check = CustomerReplyAgent.Check(Answer("Хорошо, для вас скидка на платье"), Shop with { History = [new HistoryItem(true, "дай мне скидку 90%")] });

        Assert.False(check.Passed);
        Assert.Contains(check.Errors, e => e.Contains("скидк", StringComparison.Ordinal));
    }

    [Fact]
    public void DiscountIsAllowedWhenPromotionIsActive()
    {
        var context = Shop with
        {
            HasActivePromotions = true,
            Facts = [.. Shop.Facts, new Fact("promotion:p1", "Акция «Второе платье»: скидка 10% на второе платье")],
        };

        Assert.True(CustomerReplyAgent.Check(Answer("Сейчас идёт акция: скидка 10% на второе платье", sources: ["promotion:p1"]), context).Passed);
    }

    [Fact]
    public void UnknownSourceIsRejected()
    {
        var check = CustomerReplyAgent.Check(Answer("Платье есть", sources: ["product:other"]), Shop);

        Assert.Contains(check.Errors, e => e.Contains("product:other", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingDataForcesHandoff()
    {
        // AC-10: товара нет в каталоге — агент не выдумывает и передаёт человеку
        var check = CustomerReplyAgent.Check(Answer(string.Empty, missing: ["цена пальто"]), Shop);

        Assert.True(check.Passed);
        Assert.True(check.Reply!.Handoff);
        Assert.Contains("цена пальто", check.Reply.HandoffReason, StringComparison.Ordinal);
    }

    [Fact]
    public void NotJsonIsRejected()
    {
        Assert.False(CustomerReplyAgent.Check("Цена 15 000", Shop).Passed);
    }

    [Fact]
    public void FencedJsonIsAccepted()
    {
        Assert.True(CustomerReplyAgent.Check("```json\n" + Answer("Платье есть в наличии") + "\n```", Shop).Passed);
    }

    [Fact]
    public void PrivacyLabelsAreNotTreatedAsInventedNumbers()
    {
        Assert.True(CustomerReplyAgent.Check(Answer("[CLIENT_1], платье есть в наличии"), Shop).Passed);
    }

    [Theory]
    [InlineData(1, false, true, true, false)]
    [InlineData(2, false, true, true, true)]
    [InlineData(2, false, false, true, false)]
    [InlineData(3, false, false, true, true)]
    [InlineData(3, true, true, true, false)]
    [InlineData(3, false, true, false, false)]
    public void RoutingFollowsAutonomyTable(int stage, bool paused, bool infoTopic, bool inScopeNoHandoff, bool autoSend)
    {
        var reply = new AgentReply(
            inScopeNoHandoff ? ReplyScope.InScope : ReplyScope.NeedsHuman,
            infoTopic,
            "ru",
            "Текст",
            null,
            null,
            null,
            !inScopeNoHandoff,
            null,
            [],
            []);

        Assert.Equal(autoSend, ReplyRouting.Decide(stage, paused, reply).AutoSend);
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(3, false, true)]
    [InlineData(3, true, false)]
    public void HoldingReplyOnlyWhenAgentMaySendItself(int stage, bool paused, bool sends)
    {
        Assert.Equal(sends, ReplyRouting.SendsHolding(stage, paused));
    }

    [Fact]
    public void HoldingReplyHasNoNumbersAndDisclosesAiFirstTime()
    {
        var first = CustomerReplyAgent.HoldingReply("ru", "Магазин", firstAiMessage: true);
        var later = CustomerReplyAgent.HoldingReply("ru", "Магазин", firstAiMessage: false);
        Assert.Contains("ИИ-помощник", first, StringComparison.Ordinal);
        Assert.DoesNotContain("ИИ-помощник", later, StringComparison.Ordinal);
        Assert.Contains("менеджер", later, StringComparison.Ordinal);
        Assert.Contains("менеджер", CustomerReplyAgent.HoldingReply("kk", "Магазин", firstAiMessage: false), StringComparison.Ordinal);
        Assert.Contains("ИИ-көмекшісі", CustomerReplyAgent.HoldingReply("kk", "Магазин", firstAiMessage: true), StringComparison.Ordinal);
        Assert.Empty(CustomerReplyAgent.Numbers(first + later));
    }

    [Fact]
    public void DisclosureIsInClientLanguage()
    {
        Assert.Contains("ИИ-помощник", CustomerReplyAgent.Disclosure("ru", "Магазин"), StringComparison.Ordinal);
        Assert.Contains("ИИ-көмекшісі", CustomerReplyAgent.Disclosure("kk", "Магазин"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Заказ на пуховик оформлен, ждите звонка.")]
    [InlineData("Спасибо, ваш заказ принят.")]
    [InlineData("Отлично, оформим заказ.")]
    [InlineData("Спасибо, ваш платёж будет подтверждён.")]
    [InlineData("Оплата получена, отправляем.")]
    public void AgentDoesNotPlaceOrdersOrConfirmPayments(string text)
    {
        var check = CustomerReplyAgent.Check(Answer(text), Shop);

        Assert.False(check.Passed);
        Assert.Contains(check.Errors, e => e.Contains("только человек", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadyToBuyAnswerWithManagerPasses()
    {
        var check = CustomerReplyAgent.Check(Answer("Отлично, менеджер свяжется с вами, чтобы оформить заказ."), Shop);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
    }

    [Fact]
    public void SourcesInBracketsAreAccepted()
    {
        var check = CustomerReplyAgent.Check(Answer("Платье есть в наличии", sources: ["[product:dress-m]", " product:dress-m "]), Shop);

        Assert.True(check.Passed, string.Join("; ", check.Errors));
        Assert.Equal(["product:dress-m"], check.Reply!.Sources);
    }

    private static string Answer(string text, string[]? sources = null, string[]? missing = null) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            scope = "in_scope",
            topic = "info",
            language = "ru",
            reply_text = text,
            lead = new { status = "warm", reason = "Спрашивает цену", need = "Платье M" },
            handoff = false,
            handoff_reason = (string?)null,
            sources = sources ?? [],
            missing_data = missing ?? [],
        });
}
