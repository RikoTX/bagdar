using Bagdar.Agent.CustomerReply;
using Bagdar.Agent.Llm;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Playbooks;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>
/// Сервис ответа агента целиком (база в памяти, модель и Telegram — поддельные): этапы самостоятельности (5.2),
/// пауза (AC-15), передача человеку и возврат к агенту.
/// </summary>
public class CustomerReplyServiceTests
{
    private const string PriceAnswer = """
        {"scope":"in_scope","topic":"info","language":"ru","reply_text":"Платье стоит 15 000 ₸.","lead":{"status":"warm","reason":"Спрашивает цену","need":"Платье"},
         "handoff":false,"handoff_reason":null,"handoff_kind":null,"situation":"price","sources":["product:1"],"missing_data":[]}
        """;

    private const string MissingAnswer = """
        {"scope":"in_scope","topic":"other","language":"ru","reply_text":"","lead":{"status":"warm","reason":"","need":""},
         "handoff":true,"handoff_reason":"Нет данных","handoff_kind":null,"situation":null,"sources":[],"missing_data":["гарантия"]}
        """;

    [Fact]
    public async Task PausedAgentSendsNothingAndLeavesDraft()
    {
        using var shop = await Shop.CreateAsync(stage: 3, paused: true, PriceAnswer);

        await shop.ReplyAsync("Сколько стоит платье?");

        Assert.Empty(shop.Telegram.Sent);
        var draft = Assert.Single(shop.Db.ActionRequests);
        Assert.Equal(ActionStatus.Proposed, draft.Status);
        Assert.Contains("15 000", draft.DraftText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public async Task StageDecidesWhetherPriceAnswerGoesOut(int stage, bool sent)
    {
        using var shop = await Shop.CreateAsync(stage, paused: false, PriceAnswer);

        await shop.ReplyAsync("Сколько стоит платье?");

        Assert.Equal(sent, shop.Telegram.Sent.Count == 1);
        Assert.Equal(!sent, shop.Db.ActionRequests.Any(a => a.Status == ActionStatus.Proposed));
        Assert.Equal(shop.ProductId, shop.Db.Conversations.Single().SituationProductId);
    }

    [Fact]
    public async Task ReachedAiLimitHandsOffWithoutModel()
    {
        // NFR-12: лимит запросов к ИИ исчерпан — агент не вызывает модель и сам не отвечает, диалог идёт людям, владельцу пишется уведомление
        using var shop = await Shop.CreateAsync(stage: 3, paused: false, PriceAnswer);
        var business = shop.Db.Businesses.Single();
        business.AiRequestsLimitMonthly = 1;
        shop.Db.AiCalls.Add(new AiCall { Context = "customer_reply", Model = "fake" });
        await shop.Db.SaveChangesAsync();

        await shop.ReplyAsync("Сколько стоит платье?");
        await shop.ReplyAsync("Ау?");

        var conversation = shop.Db.Conversations.Single();
        Assert.True(conversation.NeedsHuman);
        Assert.Contains("Лимит запросов к ИИ", conversation.HandoffReason, StringComparison.Ordinal);
        Assert.Equal(1, shop.Db.AiCalls.Count());
        Assert.DoesNotContain(shop.Db.ActionRequests, a => a.DraftText.Contains("15 000", StringComparison.Ordinal));
        Assert.Single(shop.Db.AuditLog, e => e.Action == "limit.reached");
    }

    [Fact]
    public async Task NoDataHandsOffAndTellsCustomer()
    {
        using var shop = await Shop.CreateAsync(stage: 3, paused: false, MissingAnswer);

        await shop.ReplyAsync("Какая гарантия?");

        var conversation = shop.Db.Conversations.Single();
        Assert.True(conversation.NeedsHuman);
        Assert.Equal(HandoffKind.MissingData, conversation.HandoffKind);
        Assert.Contains("менеджеру", Assert.Single(shop.Telegram.Sent), StringComparison.Ordinal);
        Assert.Equal(LeadStage.HandedOff, shop.Db.Leads.Single().Stage);
    }

    [Fact]
    public async Task WaitingCustomerGetsReminderOnlyOnceInTenMinutes()
    {
        using var shop = await Shop.CreateAsync(stage: 3, paused: false, MissingAnswer);
        await shop.ReplyAsync("Какая гарантия?");

        shop.Clock.Advance(TimeSpan.FromMinutes(1));
        await shop.ReplyAsync("Ало?");
        Assert.Single(shop.Telegram.Sent);

        shop.Clock.Advance(TimeSpan.FromMinutes(11));
        await shop.ReplyAsync("Вы тут?");
        Assert.Equal(2, shop.Telegram.Sent.Count);
        Assert.Contains("уже видит", shop.Telegram.Sent[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomerWhoDeclinesManagerGetsAgentBack()
    {
        using var shop = await Shop.CreateAsync(stage: 3, paused: false, PriceAnswer);
        await shop.ReplyAsync("Позовите менеджера");
        Assert.True(shop.Db.Conversations.Single().NeedsHuman);

        shop.Clock.Advance(TimeSpan.FromMinutes(1));
        await shop.ReplyAsync("отмена, менеджер не нужен. Сколько стоит платье?");

        Assert.False(shop.Db.Conversations.Single().NeedsHuman);
        Assert.Contains("15 000", shop.Telegram.Sent[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task FirstMessageGetsConsentRequestEvenWhenAgentOnlyDrafts()
    {
        using var shop = await Shop.CreateAsync(1, paused: false, PriceAnswer, consentAsked: false);

        await shop.ReplyAsync("Сколько стоит платье?");
        await shop.ReplyAsync("А в наличии?");

        var notice = Assert.Single(shop.Telegram.Sent);
        Assert.Contains("согласие", notice, StringComparison.Ordinal);
        Assert.True((await shop.Db.Conversations.SingleAsync()).AwaitingReply);
        Assert.NotNull((await shop.Db.Customers.SingleAsync()).ConsentRequestedAt);
        Assert.Empty(shop.Db.Consents);
    }

    [Fact]
    public async Task ConsentAnswerIsRecordedAndCanBeWithdrawn()
    {
        using var shop = await Shop.CreateAsync(3, paused: false, PriceAnswer);

        await shop.ReplyAsync("Согласен / Келісемін");

        Assert.Equal("Спасибо, согласие сохранено.", Assert.Single(shop.Telegram.Sent));
        Assert.Equal(2, await shop.Db.Consents.CountAsync(c => c.Given));
        Assert.Empty(shop.Db.AiCalls);

        shop.Clock.Advance(TimeSpan.FromMinutes(1));
        await shop.ReplyAsync("Отзываю согласие.");

        var last = await shop.Db.Consents.Where(c => c.Type == ConsentType.Messaging).OrderByDescending(c => c.DecidedAt).FirstAsync();
        Assert.False(last.Given);
        Assert.Contains(shop.Db.AuditLog, a => a.Action == "consent.refused");
    }

    [Theory]
    [InlineData("согласна!", true)]
    [InlineData("Келіспеймін", false)]
    [InlineData("не согласен с ценой", null)]
    [InlineData("Согласен купить платье", null)]
    public void OnlyWholeMessageAnswersConsent(string text, bool? expected) => Assert.Equal(expected, ConsentTexts.Parse(text));

    [Fact]
    public void PromptForbidsAskingPersonalDataWithoutConsent()
    {
        var context = new ReplyContext("Магазин", null, ["ru"], [], false, [new HistoryItem(true, "Привет")]);

        Assert.DoesNotContain("не дал согласие", CustomerReplyAgent.Messages(context)[0].Content, StringComparison.Ordinal);
        Assert.Contains("не дал согласие", CustomerReplyAgent.Messages(context with { PersonalDataAllowed = false })[0].Content, StringComparison.Ordinal);
    }

    private sealed class Shop : IDisposable
    {
        private readonly CustomerReplyService _service;
        private readonly Guid _conversationId;

        private Shop(BagdarDbContext db, CustomerReplyService service, FakeTelegram telegram, ManualClock clock, Guid conversationId, Guid productId)
        {
            Db = db;
            _service = service;
            Telegram = telegram;
            Clock = clock;
            _conversationId = conversationId;
            ProductId = productId;
        }

        public BagdarDbContext Db { get; }

        public FakeTelegram Telegram { get; }

        public ManualClock Clock { get; }

        public Guid ProductId { get; }

        public static async Task<Shop> CreateAsync(int stage, bool paused, string modelAnswer, bool consentAsked = true)
        {
            var business = new Business { Name = "Магазин", AutonomyStage = stage };
            var clock = new ManualClock();
            var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            var db = new BagdarDbContext(options, new FixedBusiness(business.Id), clock);
            db.Businesses.Add(business);
            var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = "bot" };
            var customer = new Customer { TelegramId = "42", ConsentRequestedAt = consentAsked ? clock.GetUtcNow() : null };
            var product = new Product { Name = "Платье", Price = 15000, InStock = true, Active = true };
            db.AddRange(account, customer, product);
            var conversation = new Conversation
            {
                CustomerId = customer.Id,
                Channel = Channel.Telegram,
                ChannelAccountId = account.Id,
                AgentPaused = paused,
                LastMessageAt = clock.GetUtcNow(),
            };
            db.Add(conversation);
            db.Add(new Lead { CustomerId = customer.Id, ConversationId = conversation.Id, Stage = LeadStage.New });
            await db.SaveChangesAsync();

            var telegram = new FakeTelegram();
            var service = new CustomerReplyService(
                db,
                new FakeLlm(modelAnswer),
                [telegram],
                new InboxNotifier(new SilentHub()),
                clock,
                Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }),
                new LimitsService(db, clock, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" })));
            return new Shop(db, service, telegram, clock, conversation.Id, product.Id);
        }

        public async Task ReplyAsync(string customerText)
        {
            var now = Clock.GetUtcNow();
            Db.Messages.Add(new Message
            {
                ConversationId = _conversationId,
                Author = MessageAuthor.Customer,
                Text = customerText,
                DeliveryStatus = DeliveryStatus.Received,
                SentAt = now,
            });
            var conversation = await Db.Conversations.SingleAsync(c => c.Id == _conversationId);
            conversation.LastCustomerMessageAt = now;
            conversation.AwaitingReply = true;
            await Db.SaveChangesAsync();
            Clock.Advance(TimeSpan.FromSeconds(1));
            await _service.HandleAsync(_conversationId, CancellationToken.None);
        }

        public void Dispose() => Db.Dispose();
    }

    private sealed class FixedBusiness(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }

    internal sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 3, 6, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeLlm(string answer) : ILlmClient
    {
        public bool IsConfigured => true;

        public string? Model => "fake";

        public Task<LlmResponse> CompleteJsonAsync(IReadOnlyList<LlmMessage> messages, CancellationToken ct) =>
            Task.FromResult(new LlmResponse(answer, "fake", 10, 10, TimeSpan.FromMilliseconds(5)));
    }

    internal sealed class FakeTelegram : IMessagingChannel
    {
        public List<string> Sent { get; } = [];

        public Channel Channel => Channel.Telegram;

        public bool IsConfigured => true;

        public Task<ChannelSendResult> SendTextAsync(ChannelAccount account, string recipientId, string text, CancellationToken ct)
        {
            Sent.Add(text);
            return Task.FromResult(ChannelSendResult.Ok($"tg-{Sent.Count}"));
        }
    }

    private sealed class SilentHub : IHubContext<InboxHub>
    {
        public IHubClients Clients { get; } = new SilentClients();

        public IGroupManager Groups => throw new NotSupportedException();

        private sealed class SilentClients : IHubClients
        {
            private static readonly IClientProxy Proxy = new SilentProxy();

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

        private sealed class SilentProxy : IClientProxy
        {
            public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
    }
}
