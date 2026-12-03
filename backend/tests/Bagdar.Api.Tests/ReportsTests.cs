using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Api.Knowledge;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>Таблица CPA и недельный отчёт из базы (FR-1201–FR-1205).</summary>
public class ReportsTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task PaymentRecalculatesCpaAndRecommendation()
    {
        var (db, post) = await SeedAsync(paid: 2);
        using var _ = db;
        var reports = Service(db);

        var before = await reports.CpaAsync(CancellationToken.None);
        var row = before.Table.Rows.Single(r => r.PostId == post.Id);
        Assert.Equal((30000, 3, 2, 40000), (row.Spend, row.Leads, row.Sales, row.Revenue));
        Assert.Equal(15000m, row.Cpa.Value);
        Assert.Equal(PublicationDecisionKind.NotEnoughData, row.Decision!.Kind);
        Assert.Contains(before.Table.Rows, r => r.Title == CpaCalculator.CampaignsTitle && r.Spend == 5000);
        Assert.Equal(35000, before.Table.Total.Spend);

        var unpaid = await db.Leads.FirstAsync(l => l.Stage != LeadStage.Paid);
        db.Sales.Add(new Sale { LeadId = unpaid.Id, Amount = 20000, SoldOn = new DateOnly(2026, 12, 3), MarkedByUserId = UserId });
        await db.SaveChangesAsync();

        var after = (await reports.CpaAsync(CancellationToken.None)).Table.Rows.Single(r => r.PostId == post.Id);
        Assert.Equal(10000m, after.Cpa.Value);
        Assert.NotEqual(PublicationDecisionKind.NotEnoughData, after.Decision!.Kind);
    }

    [Fact]
    public async Task HumanDecisionKeepsWhatSystemSuggested()
    {
        var (db, post) = await SeedAsync(paid: 1);
        using var _ = db;
        var reports = Service(db);

        var saved = await reports.DecideAsync(new DecisionRequest(post.Id, PostDecisionKind.Repeat, " ещё раз ", null), UserId, CancellationToken.None);
        var unknown = await reports.DecideAsync(new DecisionRequest(Guid.NewGuid(), PostDecisionKind.Stop, null, null), UserId, CancellationToken.None);

        Assert.Equal("R-NODATA", saved.Value!.RuleCode);
        Assert.Equal("ещё раз", saved.Value.Comment);
        Assert.Equal(404, unknown.Error?.Status);
        Assert.Single((await reports.CpaAsync(CancellationToken.None)).Decisions);
        Assert.Contains(db.AuditLog, a => a.Action == "post.decision_made");
    }

    [Fact]
    public async Task WeeklyReportIsSavedAndReadBack()
    {
        var (db, post) = await SeedAsync(paid: 2);
        using var _ = db;
        var reports = Service(db);

        var built = await reports.BuildWeeklyAsync(post.PublishOn, UserId, CancellationToken.None);

        Assert.Null(built.Error);
        Assert.Equal(WeeklyReportKind.Preliminary, built.Value!.Kind);
        var saved = Assert.Single(await reports.WeeklyListAsync(CancellationToken.None));
        Assert.Equal((1, 3, 2, 40000), (saved.Data.Posts, saved.Data.Leads, saved.Data.Sales, saved.Data.Revenue));
        Assert.Equal(1000, saved.Data.Attention.Views);
        Assert.Null(saved.Data.Interest.Likes);
        Assert.Equal("Бесплатная доставка", Assert.Single(saved.Data.Offers).Offer);
    }

    private static ReportsService Service(BagdarDbContext db) =>
        new(db, TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }));

    private static async Task<(BagdarDbContext Db, Post Post)> SeedAsync(int paid)
    {
        var business = new Business { Name = "Магазин" };
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new BagdarDbContext(options, new Fixed(business.Id), TimeProvider.System);
        db.Businesses.Add(business);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var product = new Product { Name = "Пуховик", Price = 20000, DirectCost = 8000, Active = true };
        var post = new Post
        {
            CodeWord = "ОСЕНЬ",
            Topic = "Пуховики",
            PublishOn = today.AddDays(-2),
            Status = PostStatus.Published,
            ProductId = product.Id,
            Offer = "Бесплатная доставка",
        };
        db.AddRange(product, post);
        db.Expenses.AddRange(
            new Expense { Kind = ExpenseKind.Ads, Amount = 30000, SpentOn = today, PostId = post.Id, EnteredByUserId = UserId },
            new Expense { Kind = ExpenseKind.Ads, Amount = 5000, SpentOn = today, Campaign = "Общая", EnteredByUserId = UserId });
        db.PostMetrics.Add(new PostMetric { PostId = post.Id, SnapshotOn = today, Views = 1000 });
        for (var i = 0; i < 3; i++)
        {
            var lead = new Lead
            {
                CustomerId = Guid.NewGuid(),
                ConversationId = Guid.NewGuid(),
                PostId = post.Id,
                Stage = i < paid ? LeadStage.Paid : LeadStage.InDialog,
            };
            db.Leads.Add(lead);
            if (i < paid)
            {
                db.Sales.Add(new Sale { LeadId = lead.Id, Amount = 20000, SoldOn = today, MarkedByUserId = UserId });
            }
        }

        await db.SaveChangesAsync();
        return (db, post);
    }

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
