using Bagdar.Api.Crisis;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>Помощь агента в кризисном центре (FR-1302, FR-1303, FR-1307): правила без ИИ, только факты карточки.</summary>
public class CrisisAssistantTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Seller = Guid.NewGuid();
    private static readonly Guid OtherSeller = Guid.NewGuid();

    [Theory]
    [InlineData("Клиент отравился тортом", IncidentLevel.Red)]
    [InlineData("Спам от бота в комментариях", IncidentLevel.Watch)]
    [InlineData("Жалоба: заказ не пришёл вовремя", IncidentLevel.Yellow)]
    [InlineData("Пишут, что дорого", IncidentLevel.Green)]
    [InlineData("Курьер работает медленно", IncidentLevel.Green)]
    public void LevelIsSuggestedFromFacts(string what, IncidentLevel expected)
    {
        var suggestion = CrisisAssistant.Suggest(new Incident { Title = "Инцидент", What = what });

        Assert.Equal(expected, suggestion.Level);
        Assert.False(string.IsNullOrWhiteSpace(suggestion.Reason));
    }

    [Fact]
    public void DataBreachIsAlwaysRed()
    {
        var suggestion = CrisisAssistant.Suggest(new Incident { Title = "Таблица клиентов", DataBreach = true });

        Assert.Equal(IncidentLevel.Red, suggestion.Level);
        Assert.Contains("утечка", suggestion.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Скриншот подделан, слух не подтвердился", FaultType.Rumor)]
    [InlineData("Ошибка сотрудника склада", FaultType.OurFault)]
    [InlineData("Задержка снова, уже второй раз", FaultType.AccidentRepeat)]
    [InlineData("Разовый сбой у курьерской службы", FaultType.AccidentFirst)]
    [InlineData("Мошенники взломали аккаунт магазина", FaultType.Victim)]
    [InlineData(null, FaultType.Unknown)]
    public void FaultIsSuggestedFromEvidence(string? evidence, FaultType expected)
    {
        var suggestion = CrisisAssistant.Suggest(new Incident { Title = "Инцидент", Evidence = evidence });

        Assert.Equal(expected, suggestion.FaultType);
    }

    [Fact]
    public void StatementDraftIsBilingualAndPasses()
    {
        // Шаг 5: черновик на русском и казахском, поля из карточки в обоих
        var incident = new Incident
        {
            Title = "Слух",
            What = "в торте нашли стекло",
            Evidence = "видео с камер цеха и акт проверки",
            Contact = "+7 700 000 00 00",
        };

        var action = CrisisRules.ProposeStatement(incident, StatementTemplate.Refuted, TimeZoneInfo.Utc);

        Assert.Contains("Қазақша:", action.DraftText, StringComparison.Ordinal);
        Assert.Contains("Бұл расталмады: видео с камер цеха и акт проверки", action.DraftText, StringComparison.Ordinal);
        Assert.Equal(StatementProblem.None, CrisisRules.Check(StatementTemplate.Refuted, action.DraftText));
    }

    [Theory]
    [InlineData("Мы удалим негативные отзывы и разберёмся.")]
    [InlineData("Закажем положительные отзывы, чтобы перекрыть.")]
    [InlineData("Скроем все комментарии с критикой.")]
    public void FakeReviewsAndDeletingCriticismAreForbidden(string tail)
    {
        // FR-1307: не пишет фальшивые отзывы, не советует удалять честную критику
        var text = "Мы знаем о ситуации и проверяем её. " + tail;

        Assert.Equal(StatementProblem.Forbidden, CrisisRules.Check(StatementTemplate.UnderReview, text));
        Assert.Null(CrisisAssistant.ForbiddenPhrase("Спасибо за отзыв, мы разберёмся."));
    }

    [Fact]
    public void ReputationCountsComplaintsAndMedianReply()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var t = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var counters = CrisisAssistant.Reputation(
        [
            new(a, customer, true, t, "Заказ не пришёл, верните деньги"),
            new(a, customer, false, t.AddMinutes(10), "Разбираемся"),
            new(b, Guid.NewGuid(), true, t, "Здравствуйте"),
            new(b, Guid.NewGuid(), false, t.AddMinutes(30), "Добрый день"),
            new(a, customer, true, t.AddHours(1), "Ужас какой-то"),
        ]);

        Assert.Equal(2, counters.Complaints);
        Assert.Equal(1, counters.UnhappyCustomers);
        Assert.Equal(20, counters.MedianReplyMinutes);
    }

    [Fact]
    public async Task AssistListsAffectedVisibleToSellerAndCountsReputation()
    {
        using var db = await SeedAsync();
        var incident = await db.Incidents.SingleAsync();
        var service = new CrisisService(db, new InboxNotifier(null!), TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }));

        var owner = (await service.AssistAsync(incident.Id, new InboxViewer(Owner, BusinessRole.Owner), CancellationToken.None)).Value!;
        var seller = (await service.AssistAsync(incident.Id, new InboxViewer(Seller, BusinessRole.Seller), CancellationToken.None)).Value!;

        Assert.Equal(["Айгерим", "Дана"], owner.Affected.Select(a => a.CustomerName).Order().ToArray());
        var mine = Assert.Single(seller.Affected);
        Assert.Equal("Айгерим", mine.CustomerName);
        Assert.StartsWith("Здравствуйте, Айгерим!", mine.Text, StringComparison.Ordinal);
        Assert.Contains("[решение для пострадавших]", mine.Text, StringComparison.Ordinal);

        Assert.Equal(IncidentLevel.Red, owner.Suggestion.Level);
        var stop = owner.Steps.Single(s => s.Number == 1);
        Assert.Contains(stop.Checks, c => c.Text.Contains("Зима", StringComparison.Ordinal));
        Assert.Contains(stop.Checks, c => c.Text.Contains("1 шт.", StringComparison.Ordinal));

        Assert.NotNull(owner.Reputation);
        Assert.Equal(2, owner.Reputation.During.Complaints);
        Assert.Equal(0, owner.Reputation.Before.Complaints);
    }

    private static async Task<BagdarDbContext> SeedAsync()
    {
        var business = new Business { Name = "Кондитерская" };
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new BagdarDbContext(options, new Fixed(business.Id), TimeProvider.System);
        db.Businesses.Add(business);
        var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = "bot" };
        db.Add(account);
        var now = DateTimeOffset.UtcNow;

        var free = Conversation(db, account, "Айгерим", null, now.AddHours(-2), "Ребёнок отравился вашим тортом, верните деньги");
        Conversation(db, account, "Дана", OtherSeller, now.AddHours(-1), "У меня тоже отравление, ужас");
        Conversation(db, account, "Ерлан", Seller, now.AddHours(-1), "Сколько стоит торт?");

        db.Incidents.Add(new Incident
        {
            Title = "Отравление тортом",
            What = "двое клиентов отравились тортом",
            Status = IncidentStatus.Open,
            OpenedAt = now.AddHours(-3),
            ConversationId = free.Id,
        });
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        db.Expenses.Add(new Expense { Kind = ExpenseKind.Ads, Amount = 5000, SpentOn = today.AddDays(-2), Campaign = "Зима", EnteredByUserId = Owner });
        db.Posts.Add(new Post { PublishOn = today.AddDays(1), Topic = "Новый торт", Status = PostStatus.Approved, CodeWord = "ТОРТ" });
        await db.SaveChangesAsync();
        return db;
    }

    private static Conversation Conversation(BagdarDbContext db, ChannelAccount account, string name, Guid? assigned, DateTimeOffset at, string text)
    {
        var customer = new Customer { Name = name };
        var conversation = new Conversation
        {
            CustomerId = customer.Id,
            Channel = Channel.Telegram,
            ChannelAccountId = account.Id,
            AssignedUserId = assigned,
            LastCustomerMessageAt = at,
            LastMessageAt = at,
        };
        db.AddRange(customer, conversation);
        db.Messages.Add(new Message { ConversationId = conversation.Id, Author = MessageAuthor.Customer, Text = text, SentAt = at });
        return conversation;
    }

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
