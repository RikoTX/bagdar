using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Tests;

/// <summary>Расходы (6.12, FR-1203): запись на публикацию или кампанию, журнал, удаление ошибочной, чужой бизнес не виден.</summary>
public class ExpensesTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public async Task ExpenseOnPostIsListedWithCodeWordAndLogged()
    {
        var name = Guid.NewGuid().ToString();
        var business = Guid.NewGuid();
        using var db = Create(name, business);
        var post = new Post { CodeWord = "ЗИМА", Topic = "Пуховики", PublishOn = new DateOnly(2026, 12, 1) };
        db.Posts.Add(post);
        db.Users.Add(new AppUser { Id = UserId, Name = "Маркетолог Дана", UserName = "dana" });
        await db.SaveChangesAsync();
        var service = new ExpensesService(db);

        var created = await service.CreateAsync(
            new ExpenseRequest(ExpenseKind.Ads, 15000, new DateOnly(2026, 12, 2), post.Id, null, " таргет "),
            UserId,
            CancellationToken.None);

        Assert.Null(created.Error);
        var list = await service.ListAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), CancellationToken.None);
        var item = Assert.Single(list);
        Assert.Equal("ЗИМА", item.PostCodeWord);
        Assert.Equal("Пуховики", item.PostTopic);
        Assert.Equal("таргет", item.Note);
        Assert.Equal("Маркетолог Дана", item.EnteredBy);
        Assert.Empty(await service.ListAsync(new DateOnly(2026, 12, 3), null, CancellationToken.None));

        var audit = Assert.Single(db.AuditLog);
        Assert.Equal("expense.created", audit.Action);
        Assert.Equal(UserId, audit.ActorUserId);
        Assert.Contains("15000", audit.AfterJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownPostIsRejected()
    {
        using var db = Create(Guid.NewGuid().ToString(), Guid.NewGuid());
        var result = await new ExpensesService(db).CreateAsync(
            new ExpenseRequest(ExpenseKind.Shooting, 5000, new DateOnly(2026, 12, 2), Guid.NewGuid(), null, null),
            UserId,
            CancellationToken.None);

        Assert.Equal(400, result.Error?.Status);
        Assert.Empty(db.Expenses);
    }

    [Fact]
    public async Task DeletedExpenseStaysInJournal()
    {
        using var db = Create(Guid.NewGuid().ToString(), Guid.NewGuid());
        var service = new ExpensesService(db);
        var created = await service.CreateAsync(
            new ExpenseRequest(ExpenseKind.Blogger, 40000, new DateOnly(2026, 12, 2), null, "Новый год", null),
            UserId,
            CancellationToken.None);

        var deleted = await service.DeleteAsync(created.Value!.Id, UserId, CancellationToken.None);
        var again = await service.DeleteAsync(created.Value.Id, UserId, CancellationToken.None);

        Assert.True(deleted.Value);
        Assert.Equal(404, again.Error?.Status);
        Assert.Empty(db.Expenses);
        var log = db.AuditLog.OrderBy(a => a.CreatedAt).ToList();
        Assert.Equal(["expense.created", "expense.deleted"], log.Select(a => a.Action));
        using var before = System.Text.Json.JsonDocument.Parse(log[1].BeforeJson!);
        Assert.Equal("Новый год", before.RootElement.GetProperty("campaign").GetString());
    }

    [Fact]
    public async Task OtherBusinessExpensesAreInvisible()
    {
        var name = Guid.NewGuid().ToString();
        var mine = Guid.NewGuid();
        var other = Guid.NewGuid();
        using (var otherDb = Create(name, other))
        {
            await new ExpensesService(otherDb).CreateAsync(
                new ExpenseRequest(ExpenseKind.Ads, 1000, new DateOnly(2026, 12, 2), null, "Чужая", null),
                UserId,
                CancellationToken.None);
        }

        using var db = Create(name, mine);
        var service = new ExpensesService(db);
        var foreign = await db.Expenses.IgnoreQueryFilters().SingleAsync();

        Assert.Empty(await service.ListAsync(null, null, CancellationToken.None));
        Assert.Equal(404, (await service.DeleteAsync(foreign.Id, UserId, CancellationToken.None)).Error?.Status);
    }

    [Theory]
    [InlineData(0, "Кампания", false)]
    [InlineData(1000, null, false)]
    [InlineData(1000, "  ", false)]
    [InlineData(1000, "Кампания", true)]
    public void ValidatorNeedsPositiveAmountAndPostOrCampaign(long amount, string? campaign, bool valid)
    {
        var result = new ExpenseRequestValidator().Validate(
            new ExpenseRequest(ExpenseKind.Ads, amount, new DateOnly(2026, 12, 2), null, campaign, null));

        Assert.Equal(valid, result.IsValid);
    }

    private static BagdarDbContext Create(string databaseName, Guid businessId)
    {
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(databaseName).Options;
        var db = new BagdarDbContext(options, new Fixed(businessId), TimeProvider.System);
        if (!db.Businesses.IgnoreQueryFilters().Any(b => b.Id == businessId))
        {
            db.Businesses.Add(new Business { Id = businessId, Name = "Магазин" });
            db.SaveChanges();
        }

        return db;
    }

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
