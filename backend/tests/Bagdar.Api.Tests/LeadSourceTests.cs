using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>Источник лида (FR-302): кодовое слово, ссылка на бота и на публикацию; ручная правка человеком.</summary>
public class LeadSourceTests
{
    private static readonly SourcePost Autumn = new(Guid.CreateVersion7(), "ОСЕНЬ", "https://www.instagram.com/p/AbC123/");
    private static readonly SourcePost Reel = new(Guid.CreateVersion7(), "REELB", null);
    private static readonly IReadOnlyList<SourcePost> Posts = [Autumn, Reel];

    [Theory]
    [InlineData("Здравствуйте, осень! Есть пуховик?", "ОСЕНЬ")]
    [InlineData("код reelb", "REELB")]
    [InlineData("видел пост instagram.com/p/AbC123 сколько стоит?", "ОСЕНЬ")]
    [InlineData("Осенью куплю", null)]
    [InlineData("Сколько стоит пуховик?", null)]
    public void DetectsCodeWordAndPostLink(string text, string? expected)
    {
        Assert.Equal(expected, LeadSource.Detect(text, Posts)?.CodeWord);
    }

    [Fact]
    public void BotLinkFromPostGivesSourceEvenWithCyrillicCode()
    {
        var link = LeadSource.TelegramLink("@shop_bot", Autumn.Id)!;
        var payload = link[(link.IndexOf("start=", StringComparison.Ordinal) + "start=".Length)..];

        Assert.StartsWith("https://t.me/shop_bot?start=p", link, StringComparison.Ordinal);
        Assert.Matches("^[A-Za-z0-9_-]{1,64}$", payload);
        Assert.Equal(Autumn, LeadSource.Detect("/start " + payload, Posts));
        Assert.Null(LeadSource.TelegramLink(null, Autumn.Id));
    }

    [Fact]
    public async Task ManualSourceIsSavedAndCanBeCleared()
    {
        var business = new Business { Name = "Магазин" };
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new BagdarDbContext(options, new Fixed(business.Id), TimeProvider.System);
        db.Businesses.Add(business);
        var post = new Post { CodeWord = "ОСЕНЬ", Topic = "Пуховики к зиме", PublishOn = new DateOnly(2026, 12, 1) };
        var customer = new Customer { Name = "Айгерим" };
        var conversation = new Conversation { CustomerId = customer.Id, Channel = Channel.Telegram, ChannelAccountId = Guid.NewGuid() };
        var lead = new Lead { CustomerId = customer.Id, ConversationId = conversation.Id, Stage = LeadStage.New };
        db.AddRange(post, customer, conversation, lead);
        await db.SaveChangesAsync();
        var service = new LeadsService(db, new InboxNotifier(new NullHub()), TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }));

        var set = await service.SetSourceAsync(lead.Id, new SetLeadSourceRequest(post.Id), Guid.NewGuid(), CancellationToken.None);
        Assert.Equal("ОСЕНЬ", set.Value!.PromoCode);
        Assert.Equal("Пуховики к зиме", set.Value.PostTopic);
        Assert.True(set.Value.SourceSetManually);

        var missing = await service.SetSourceAsync(lead.Id, new SetLeadSourceRequest(Guid.NewGuid()), Guid.NewGuid(), CancellationToken.None);
        Assert.Equal(404, missing.Error!.Status);

        var cleared = await service.SetSourceAsync(lead.Id, new SetLeadSourceRequest(null), Guid.NewGuid(), CancellationToken.None);
        Assert.Null(cleared.Value!.PromoCode);
        Assert.Null(cleared.Value.PostId);
        Assert.Contains(db.AuditLog, a => a.Action == "lead.source_set");
    }

    [Fact]
    public async Task InboundMessageWithCodeWordGivesLeadItsSource()
    {
        var services = new ServiceCollection();
        var database = Guid.NewGuid().ToString();
        services.AddDbContext<BagdarDbContext>(o => o.UseInMemoryDatabase(database));
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<HttpBusinessContext>();
        services.AddScoped<IBusinessContext>(sp => sp.GetRequiredService<HttpBusinessContext>());
        services.AddSingleton<IHubContext<InboxHub>, NullHub>();
        services.AddSingleton<InboxNotifier>();
        await using var provider = services.BuildServiceProvider();

        var business = new Business { Name = "Магазин" };
        var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = "bot", BusinessId = business.Id };
        var post = new Post { CodeWord = "ОСЕНЬ", Topic = "Пуховики к зиме", PublishOn = new DateOnly(2026, 12, 1), BusinessId = business.Id };
        await using (var scope = provider.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<HttpBusinessContext>().UseBusiness(business.Id);
            var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();
            db.AddRange(business, account, post);
            await db.SaveChangesAsync();
        }

        var store = new InboundMessageStore(provider.GetRequiredService<IServiceScopeFactory>(), new AgentWorkList());
        await store.SaveAsync(new InboundMessage(account, "42", "Айгерим", null, null, "tg-1", DateTimeOffset.UtcNow, "Здравствуйте"), CancellationToken.None);
        await store.SaveAsync(new InboundMessage(account, "42", "Айгерим", null, null, "tg-2", DateTimeOffset.UtcNow, "Видела пост, код осень"), CancellationToken.None);

        await using var check = provider.CreateAsyncScope();
        check.ServiceProvider.GetRequiredService<HttpBusinessContext>().UseBusiness(business.Id);
        var lead = await check.ServiceProvider.GetRequiredService<BagdarDbContext>().Leads.SingleAsync();
        Assert.Equal(post.Id, lead.PostId);
        Assert.Equal("ОСЕНЬ", lead.PromoCode);
        Assert.False(lead.SourceSetManually);
    }

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }

    private sealed class NullHub : IHubContext<InboxHub>
    {
        public IHubClients Clients { get; } = new NullClients();

        public IGroupManager Groups => throw new NotSupportedException();

        private sealed class NullClients : IHubClients
        {
            private static readonly IClientProxy Proxy = new NullProxy();

            public IClientProxy All => Proxy;

            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;

            public IClientProxy Client(string connectionId) => Proxy;

            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;

            public IClientProxy Group(string groupName) => Proxy;

            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;

            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;

            public IClientProxy User(string userId) => Proxy;

            public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
        }

        private sealed class NullProxy : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }
}
