using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Playbooks;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Members;
using Bagdar.Domain.Playbooks;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Tests;

/// <summary>Инструкции с версиями (API-PLAYBOOKS) и лимиты расходов (NFR-12).</summary>
public class PlaybooksAndLimitsTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Marketer = Guid.NewGuid();

    [Fact]
    public async Task NewVersionIsProposedAndOnlyActivationMakesItWork()
    {
        using var db = Db(out _);
        var service = new PlaybooksService(db, TimeProvider.System);

        var v1 = await service.CreateAsync(new CreatePlaybookRequest(PlaybookType.Crisis, ["Остановить рекламу", "  Защитить людей  "], "Первая"), Marketer, CancellationToken.None);

        Assert.Equal(1, v1.Version);
        Assert.Equal(PlaybookStatus.Proposed, v1.Status);
        Assert.Equal("Защитить людей", v1.Items[1]);
        Assert.Null(await service.ActiveAsync(PlaybookType.Crisis, CancellationToken.None));

        await service.ActivateAsync(v1.Id, Owner, CancellationToken.None);
        Assert.Equal(1, (await service.ActiveAsync(PlaybookType.Crisis, CancellationToken.None))?.Version);
        Assert.Contains(db.AuditLog, e => e.Action == "playbook.proposed");
        Assert.Contains(db.AuditLog, e => e.Action == "playbook.activated");
    }

    [Fact]
    public async Task ActivatingNewVersionArchivesOldOneAndRepeatIs409()
    {
        using var db = Db(out _);
        var service = new PlaybooksService(db, TimeProvider.System);
        var v1 = await service.CreateAsync(new CreatePlaybookRequest(PlaybookType.Sales, ["Отвечать за 15 минут"], null), Owner, CancellationToken.None);
        var v2 = await service.CreateAsync(new CreatePlaybookRequest(PlaybookType.Sales, ["Отвечать за 10 минут"], "Быстрее"), Owner, CancellationToken.None);
        var crisis = await service.CreateAsync(new CreatePlaybookRequest(PlaybookType.Crisis, ["Стоп"], null), Owner, CancellationToken.None);

        await service.ActivateAsync(v1.Id, Owner, CancellationToken.None);
        await service.ActivateAsync(crisis.Id, Owner, CancellationToken.None);
        await service.ActivateAsync(v2.Id, Owner, CancellationToken.None);
        var again = await service.ActivateAsync(v2.Id, Owner, CancellationToken.None);

        var list = await service.ListAsync(PlaybookType.Sales, CancellationToken.None);
        Assert.Equal([2, 1], list.Versions.Select(v => v.Version).ToArray());
        Assert.Equal([PlaybookStatus.Active, PlaybookStatus.Archived], list.Versions.Select(v => v.Status).ToArray());
        Assert.NotEmpty(list.Template);
        Assert.Equal(409, again.Error?.Status);

        // Другой вид не затронут
        Assert.Equal(PlaybookStatus.Active, db.Playbooks.Single(p => p.Id == crisis.Id).Status);
    }

    [Fact]
    public void CrisisTemplateItemsMatchCrisisSteps()
    {
        // Шаг N кризисного центра ссылается на пункт N заготовки
        var items = PlaybookDefaults.Items(PlaybookType.Crisis);
        foreach (var step in Domain.Crisis.CrisisRules.Steps)
        {
            Assert.StartsWith(step.Title, items[step.Number - 1], StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(BusinessRole.Owner, true, true)]
    [InlineData(BusinessRole.Manager, true, false)]
    [InlineData(BusinessRole.Marketer, true, false)]
    [InlineData(BusinessRole.Targetologist, false, false)]
    [InlineData(BusinessRole.Seller, false, false)]
    public void MarketerProposesOwnerActivates(BusinessRole role, bool propose, bool activate)
    {
        // Таблица 3: инструкции — владелец редактирует и утверждает, маркетолог предлагает правки, продавец — нет
        var options = new AuthorizationOptions();
        options.AddBagdarPolicies();
        bool Allows(string policy) => options.GetPolicy(policy)!.Requirements
            .OfType<RolesAuthorizationRequirement>()
            .Single().AllowedRoles.Contains(role.ToString());

        Assert.Equal(propose, Allows(Policies.ProposePlaybook));
        Assert.Equal(activate, Allows(Policies.ManagePlaybooks));
    }

    [Fact]
    public void EmptyItemIsRejected()
    {
        var validator = new CreatePlaybookRequestValidator();

        Assert.False(validator.Validate(new CreatePlaybookRequest(PlaybookType.Sales, ["Пункт", " "], null)).IsValid);
        Assert.False(validator.Validate(new CreatePlaybookRequest(PlaybookType.Sales, [], null)).IsValid);
        Assert.True(validator.Validate(new CreatePlaybookRequest(PlaybookType.Sales, ["Пункт"], null)).IsValid);
    }

    [Fact]
    public async Task AiLimitIsCountedThisMonthAndNotifiesOnce()
    {
        using var db = Db(out var business);
        business.AiRequestsLimitMonthly = 2;
        db.AiCalls.AddRange(new AiCall { Context = "x", Model = "m" }, new AiCall { Context = "x", Model = "m" });
        await db.SaveChangesAsync();
        var limits = Limits(db);

        var first = await limits.CheckAsync(business, Channel.Telegram, CancellationToken.None);
        await db.SaveChangesAsync();
        var second = await limits.CheckAsync(business, Channel.Telegram, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(first.Reached);
        Assert.True(second.Reached);
        Assert.Equal(2, first.AiRequests);
        Assert.Single(db.AuditLog, e => e.Action == "limit.reached");
        Assert.True((await limits.GetAsync(CancellationToken.None)).LimitReached);
    }

    [Fact]
    public async Task PaidMessagesLimitStopsOnlyWhatsApp()
    {
        using var db = Db(out var business);
        business.PaidMessagesLimitMonthly = 1;
        var account = new ChannelAccount { Channel = Channel.WhatsApp, ExternalId = "wa" };
        var customer = new Customer { Name = "Клиент" };
        var whatsapp = new Conversation { CustomerId = customer.Id, Channel = Channel.WhatsApp, ChannelAccountId = account.Id };
        db.AddRange(account, customer, whatsapp);
        db.Messages.Add(new Message { ConversationId = whatsapp.Id, Author = MessageAuthor.Ai, Text = "Здравствуйте", SentAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var limits = Limits(db);

        Assert.True((await limits.CheckAsync(business, Channel.WhatsApp, CancellationToken.None)).Reached);
        Assert.False((await limits.CheckAsync(business, Channel.Telegram, CancellationToken.None)).Reached);
    }

    [Fact]
    public async Task ChangingLimitsIsLoggedAndResetsNotice()
    {
        using var db = Db(out var business);
        business.LimitReachedNotifiedFor = new DateOnly(2026, 12, 1);
        await db.SaveChangesAsync();

        var result = await Limits(db).UpdateAsync(new UpdateLimitsRequest(500, null, 3, 3, 2), Owner, CancellationToken.None);

        Assert.Equal(500, result.AiRequestsLimitMonthly);
        Assert.Equal(3, result.MinSales);
        Assert.Null(db.Businesses.Single().LimitReachedNotifiedFor);
        Assert.Single(db.AuditLog, e => e.Action == "limits.changed");
    }

    private static LimitsService Limits(BagdarDbContext db) =>
        new(db, TimeProvider.System, Options.Create(new RegionOptions { TimeZoneId = "Asia/Almaty" }));

    private static BagdarDbContext Db(out Business business)
    {
        business = new Business { Name = "Магазин" };
        var options = new DbContextOptionsBuilder<BagdarDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new BagdarDbContext(options, new Fixed(business.Id), TimeProvider.System);
        db.Businesses.Add(business);
        db.SaveChanges();
        return db;
    }

    private sealed class Fixed(Guid id) : IBusinessContext
    {
        public Guid? BusinessId => id;
    }
}
