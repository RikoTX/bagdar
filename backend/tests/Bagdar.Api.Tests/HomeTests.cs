using Bagdar.Api.Home;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Leads;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>Главная (SCR-02): что требует внимания, с учётом роли.</summary>
public class HomeTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Seller = Guid.NewGuid();
    private static readonly Guid OtherSeller = Guid.NewGuid();

    [Fact]
    public async Task OwnerSeesEverythingWithHandoffFirst()
    {
        using var db = await SeedAsync();

        var home = await Service(db).GetAsync(new InboxViewer(Owner, BusinessRole.Owner), CancellationToken.None);

        Assert.Equal(3, home.AttentionTotal);
        Assert.True(home.Attention[0].NeedsHuman);
        Assert.Equal("Просит менеджера", home.Attention[0].HandoffReason);
        Assert.Equal("Есть размер M?", home.Attention[0].LastMessage);
        Assert.Equal(2, home.HotLeadsTotal);
        Assert.DoesNotContain(home.HotLeads, l => l.Stage == LeadStage.Paid);
        Assert.Equal(2, home.DraftsWaiting);
        Assert.Equal(1, home.AnalysesInReview);
        var incident = Assert.Single(home.Incidents);
        Assert.Equal("Жалоба на доставку", incident.Title);
        Assert.NotNull(home.Spend);
        Assert.Equal(20000, home.Spend.Expenses);
    }

    [Fact]
    public async Task SellerSeesOnlyOwnAndFreeWithoutSpend()
    {
        using var db = await SeedAsync();

        var home = await Service(db).GetAsync(new InboxViewer(Seller, BusinessRole.Seller), CancellationToken.None);

        Assert.Equal(2, home.AttentionTotal);
        Assert.Equal(1, home.HotLeadsTotal);
        Assert.Equal(1, home.DraftsWaiting);
        Assert.Null(home.AnalysesInReview);
        Assert.Null(home.Spend);
    }

    [Fact]
    public async Task ManagerSeesWholeTeamInboxWithoutAnalysesAndSpend()
    {
        using var db = await SeedAsync();

        var home = await Service(db).GetAsync(new InboxViewer(Guid.NewGuid(), BusinessRole.Manager), CancellationToken.None);

        Assert.Equal(3, home.AttentionTotal);
        Assert.Equal(2, home.HotLeadsTotal);
        Assert.Equal(2, home.DraftsWaiting);
        Assert.Null(home.AnalysesInReview);
        Assert.Null(home.Spend);
    }

    [Fact]
    public async Task MarketerSeesAnalysesAndSpendWithoutInbox()
    {
        using var db = await SeedAsync();

        var home = await Service(db).GetAsync(new InboxViewer(Guid.NewGuid(), BusinessRole.Marketer), CancellationToken.None);

        Assert.Null(home.AttentionTotal);
        Assert.Empty(home.Attention);
        Assert.Null(home.HotLeadsTotal);
        Assert.Empty(home.HotLeads);
        Assert.Null(home.DraftsWaiting);
        Assert.Equal(1, home.AnalysesInReview);
        Assert.NotNull(home.Spend);
    }

    [Fact]
    public async Task TargetologistSeesOnlySpend()
    {
        using var db = await SeedAsync();

        var home = await Service(db).GetAsync(new InboxViewer(Guid.NewGuid(), BusinessRole.Targetologist), CancellationToken.None);

        Assert.Null(home.AttentionTotal);
        Assert.Null(home.HotLeadsTotal);
        Assert.Null(home.DraftsWaiting);
        Assert.Null(home.AnalysesInReview);
        Assert.NotNull(home.Spend);
        Assert.Equal(20000, home.Spend.Expenses);
    }

    private static HomeService Service(BagdarDbContext db) =>
        new(
            db,
            TimeProvider.System,
            Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }),
            new Playbooks.LimitsService(db, TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" })));

    private static async Task<BagdarDbContext> SeedAsync()
    {
        var business = new Business { Name = "Магазин" };
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new BagdarDbContext(options, new Fixed(business.Id), TimeProvider.System);
        db.Businesses.Add(business);
        var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = "bot" };
        db.Add(account);
        var now = DateTimeOffset.UtcNow;

        // Свободный диалог, агент передал человеку
        var handed = Conversation(db, account, "Айгерим", null, now.AddMinutes(-5), needsHuman: true);
        db.Messages.Add(new Message { ConversationId = handed.Id, Author = MessageAuthor.Customer, Text = "Есть размер M?", SentAt = now.AddMinutes(-5) });
        // Диалог продавца, клиент ждёт ответа
        var mine = Conversation(db, account, "Ерлан", Seller, now.AddMinutes(-30), needsHuman: false);
        // Диалог другого продавца
        var others = Conversation(db, account, "Дана", OtherSeller, now.AddMinutes(-60), needsHuman: false);

        db.Leads.AddRange(
            Lead(handed, LeadStage.InDialog, null),
            Lead(others, LeadStage.HandedOff, OtherSeller),
            Lead(mine, LeadStage.Paid, Seller));

        db.ActionRequests.AddRange(
            new ActionRequest { Type = ActionType.SendMessage, Status = ActionStatus.Proposed, ConversationId = mine.Id, DraftText = "Да" },
            new ActionRequest { Type = ActionType.SendMessage, Status = ActionStatus.Proposed, ConversationId = others.Id, DraftText = "Нет" },
            new ActionRequest { Type = ActionType.SendMessage, Status = ActionStatus.Executed, ConversationId = mine.Id, DraftText = "Ок" });

        db.Incidents.AddRange(
            new Incident { Title = "Жалоба на доставку", Status = IncidentStatus.Open },
            new Incident { Title = "Старый", Status = IncidentStatus.Closed });

        var inReview = Analysis("a");
        inReview.SubmitForReview();
        db.AnalysisResults.AddRange(inReview, Analysis("b"));

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        db.Expenses.AddRange(
            new Expense { Kind = ExpenseKind.Ads, Amount = 20000, SpentOn = today, Campaign = "Зима", EnteredByUserId = Owner },
            new Expense { Kind = ExpenseKind.Ads, Amount = 99000, SpentOn = today.AddMonths(-2), Campaign = "Осень", EnteredByUserId = Owner });

        await db.SaveChangesAsync();
        return db;
    }

    private static Conversation Conversation(BagdarDbContext db, ChannelAccount account, string name, Guid? assigned, DateTimeOffset at, bool needsHuman)
    {
        var customer = new Customer { Name = name };
        var conversation = new Conversation
        {
            CustomerId = customer.Id,
            Channel = Channel.Telegram,
            ChannelAccountId = account.Id,
            AssignedUserId = assigned,
            AwaitingReply = !needsHuman,
            NeedsHuman = needsHuman,
            HandoffReason = needsHuman ? "Просит менеджера" : null,
            HandedOffAt = needsHuman ? at : null,
            LastCustomerMessageAt = at,
            LastMessageAt = at,
        };
        db.AddRange(customer, conversation);
        return conversation;
    }

    private static AnalysisResult Analysis(string hash) => new()
    {
        Tool = AnalysisTool.Leads,
        ParametersJson = "{}",
        InputHash = hash,
        FormulaVersion = "1",
        ResultJson = "{}",
        SourcesJson = "[]",
    };

    private static Lead Lead(Conversation conversation, LeadStage stage, Guid? seller) => new()
    {
        CustomerId = conversation.CustomerId,
        ConversationId = conversation.Id,
        Stage = stage,
        Temperature = LeadTemperature.Hot,
        SellerUserId = seller,
    };

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
