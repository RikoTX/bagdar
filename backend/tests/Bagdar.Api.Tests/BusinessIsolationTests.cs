using System.Reflection;
using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Api.Controllers;
using Bagdar.Api.Crisis;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Leads;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>
/// Изоляция бизнесов (AC-13, ROLE-03, DATA-9.0): один бизнес не видит, не меняет и не пишет данные другого.
/// Два бизнеса в одной базе; каждый запрос идёт от имени одного из них, как после входа.
/// </summary>
public class BusinessIsolationTests
{
    private static readonly Guid UserA = Guid.NewGuid();
    private static readonly Guid UserB = Guid.NewGuid();

    [Fact]
    public async Task ForeignLeadByIdIs404()
    {
        // AC-13: лид другого бизнеса по ID → 404
        var world = await SeedAsync();
        using var db = world.ContextFor(world.B);
        var controller = new LeadsController(Leads(db), null!, null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var foreign = await controller.GetAsync(world.LeadA, CancellationToken.None);
        var own = await controller.GetAsync(world.LeadB, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, Assert.IsType<ObjectResult>(foreign).StatusCode);
        Assert.IsType<OkObjectResult>(own);
    }

    [Fact]
    public async Task ForeignLeadCannotBeChangedOrSold()
    {
        var world = await SeedAsync();
        using var db = world.ContextFor(world.B);
        var leads = Leads(db);

        var update = await leads.UpdateAsync(
            world.LeadA,
            new UpdateLeadRequest(LeadStage.Refused, null, null, null, null, null),
            UserB,
            CancellationToken.None);
        var sale = await leads.MarkSaleAsync(world.LeadA, new MarkSaleRequest(100_000, null), UserB, CancellationToken.None);

        Assert.Equal(StatusCodes.Status404NotFound, update.Error?.Status);
        Assert.Equal(StatusCodes.Status404NotFound, sale.Error?.Status);

        // Лид бизнеса A не изменился, продажи не появилось
        using var check = world.ContextFor(world.A);
        var lead = await check.Leads.SingleAsync(l => l.Id == world.LeadA);
        Assert.Equal(LeadStage.InDialog, lead.Stage);
        Assert.Equal(1, await check.Sales.CountAsync());
    }

    [Fact]
    public async Task ForeignExpenseAndIncidentAre404()
    {
        var world = await SeedAsync();
        using var db = world.ContextFor(world.B);
        var region = Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" });
        var expenses = new ExpensesService(db);
        var crisis = new CrisisService(db, new InboxNotifier(null!), TimeProvider.System, region);
        var viewer = new InboxViewer(UserB, BusinessRole.Owner);

        Assert.Equal(StatusCodes.Status404NotFound, (await expenses.DeleteAsync(world.ExpenseA, UserB, CancellationToken.None)).Error?.Status);
        Assert.Equal(StatusCodes.Status404NotFound, (await crisis.GetAsync(world.IncidentA, CancellationToken.None)).Error?.Status);
        Assert.Equal(StatusCodes.Status404NotFound, (await crisis.AssistAsync(world.IncidentA, viewer, CancellationToken.None)).Error?.Status);

        using var check = world.ContextFor(world.A);
        Assert.True(await check.Expenses.AnyAsync(e => e.Id == world.ExpenseA));
    }

    [Fact]
    public async Task ListsShowOnlyOwnRows()
    {
        // Каждая таблица с business_id отдаёт бизнесу B только его строки — проверка по всей модели, а не по списку таблиц
        var world = await SeedAsync();
        using var db = world.ContextFor(world.B);

        var checkedTables = 0;
        foreach (var type in ScopedTypes(db))
        {
            var rows = await RowsAsync(db, type);
            Assert.All(rows, r => Assert.Equal(world.B, r));
            checkedTables++;
        }

        Assert.True(checkedTables > 10);
        Assert.Equal(world.B, Assert.Single(await db.Businesses.ToListAsync()).Id);
        Assert.Equal("Бизнес B", Assert.Single(await db.Customers.ToListAsync()).Name);
        Assert.Single(await db.Leads.ToListAsync());
        Assert.Single(await db.Messages.ToListAsync());
        Assert.Single(await db.Sales.ToListAsync());
        Assert.Single(await db.Expenses.ToListAsync());
        Assert.Single(await db.Incidents.ToListAsync());
    }

    [Fact]
    public async Task CannotWriteIntoForeignBusiness()
    {
        var world = await SeedAsync();
        using var db = world.ContextFor(world.B);

        db.Customers.Add(new Customer { BusinessId = world.A, Name = "Подброшенный" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task WithoutBusinessNothingIsVisible()
    {
        // Запрос без бизнеса в сессии не видит ничего
        var world = await SeedAsync();
        using var db = world.ContextFor(null);

        Assert.Empty(await db.Leads.ToListAsync());
        Assert.Empty(await db.Customers.ToListAsync());
        Assert.Empty(await db.Businesses.ToListAsync());
    }

    [Fact]
    public void EveryBusinessTableHasFilter()
    {
        // Новая таблица с business_id не может забыть фильтр: проверяем всю модель
        using var db = new World().ContextFor(Guid.NewGuid());

        foreach (var entity in db.Model.GetEntityTypes().Where(e => typeof(IBusinessScoped).IsAssignableFrom(e.ClrType)))
        {
            Assert.True(entity.GetDeclaredQueryFilters().Count > 0, $"У {entity.ClrType.Name} нет фильтра по бизнесу");
        }
    }

    private static LeadsService Leads(BagdarDbContext db) =>
        new(db, new InboxNotifier(null!), TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }));

    private static IEnumerable<Type> ScopedTypes(BagdarDbContext db) =>
        db.Model.GetEntityTypes().Select(e => e.ClrType).Where(t => typeof(IBusinessScoped).IsAssignableFrom(t) && !t.IsAbstract).Distinct();

    private static readonly MethodInfo RowsMethod = typeof(BusinessIsolationTests).GetMethod(nameof(Rows), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Task<List<Guid>> RowsAsync(BagdarDbContext db, Type type) =>
        (Task<List<Guid>>)RowsMethod.MakeGenericMethod(type).Invoke(null, [db])!;

    private static Task<List<Guid>> Rows<T>(BagdarDbContext db)
        where T : class, IBusinessScoped =>
        db.Set<T>().AsNoTracking().Select(e => e.BusinessId).ToListAsync();

    /// <summary>Два бизнеса с одинаковым набором данных: клиент, диалог, сообщение, лид, продажа, расход, инцидент.</summary>
    private static async Task<World> SeedAsync()
    {
        var world = new World();
        (world.LeadA, world.ExpenseA, world.IncidentA) = await SeedBusinessAsync(world, world.A, "Бизнес A", UserA);
        (world.LeadB, _, _) = await SeedBusinessAsync(world, world.B, "Бизнес B", UserB);
        return world;
    }

    private static async Task<(Guid Lead, Guid Expense, Guid Incident)> SeedBusinessAsync(World world, Guid businessId, string name, Guid user)
    {
        using var db = world.ContextFor(businessId);
        db.Businesses.Add(new Business { Id = businessId, Name = name });
        var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = $"bot-{name}" };
        var customer = new Customer { Name = name };
        var conversation = new Conversation { CustomerId = customer.Id, Channel = Channel.Telegram, ChannelAccountId = account.Id };
        var lead = new Lead { CustomerId = customer.Id, ConversationId = conversation.Id, Stage = LeadStage.InDialog };
        var expense = new Expense { Kind = ExpenseKind.Ads, Amount = 10_000, SpentOn = new DateOnly(2026, 12, 1), Campaign = name, EnteredByUserId = user };
        var incident = new Incident { Title = $"Жалоба {name}", Status = IncidentStatus.Open, OpenedAt = DateTimeOffset.UtcNow };
        db.AddRange(account, customer, conversation, lead, expense, incident);
        db.Messages.Add(new Message { ConversationId = conversation.Id, Author = MessageAuthor.Customer, Text = "Здравствуйте", SentAt = DateTimeOffset.UtcNow });
        db.Sales.Add(new Sale { LeadId = lead.Id, Amount = 50_000, SoldOn = new DateOnly(2026, 12, 2), MarkedByUserId = user });
        await db.SaveChangesAsync();
        return (lead.Id, expense.Id, incident.Id);
    }

    private sealed class World
    {
        private readonly string _database = Guid.NewGuid().ToString();

        public Guid A { get; } = Guid.NewGuid();

        public Guid B { get; } = Guid.NewGuid();

        public Guid LeadA { get; set; }

        public Guid LeadB { get; set; }

        public Guid ExpenseA { get; set; }

        public Guid IncidentA { get; set; }

        public BagdarDbContext ContextFor(Guid? businessId) =>
            new(new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(_database).Options, new Fixed(businessId), TimeProvider.System);
    }

    private sealed class Fixed(Guid? id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
