using System.Text;
using System.Text.Json;
using Bagdar.Api.Analyses;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Common;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Tests;

/// <summary>Выгрузка лидов (FR-308) идёт через проверку: снимок с полями карточки, хеш меняется вместе с лидами; CSV (FR-1701).</summary>
public class LeadsExportTests
{
    [Fact]
    public async Task SnapshotHasCardFieldsAndHashFollowsLeads()
    {
        using var db = await SeedAsync();
        var tool = new LeadsTool(db);
        using var empty = JsonDocument.Parse("{}");

        var first = await tool.RunAsync(empty.RootElement, CancellationToken.None);
        var table = Assert.Single(first.Output.Tables);
        Assert.Contains("Источник", table.Columns);
        Assert.Contains("Причина отказа", table.Columns);
        var row = Assert.Single(table.Rows);
        Assert.Equal("Айгерим", row[1].Text);
        Assert.Equal("неизвестен", row[4].Text);
        Assert.Equal("Передан продавцу", row[7].Text);

        var same = await tool.RunAsync(empty.RootElement, CancellationToken.None);
        Assert.Equal(first.InputHash, same.InputHash);

        db.Leads.Single().Stage = LeadStage.Paid;
        await db.SaveChangesAsync();
        var changed = await tool.RunAsync(empty.RootElement, CancellationToken.None);
        Assert.NotEqual(first.InputHash, changed.InputHash);
    }

    [Fact]
    public async Task NoLeadsIsParametersError()
    {
        using var db = Create(out _);
        using var empty = JsonDocument.Parse("{}");

        await Assert.ThrowsAsync<AnalysisParametersException>(() => new LeadsTool(db).RunAsync(empty.RootElement, CancellationToken.None));
    }

    [Fact]
    public void CsvUsesSemicolonBomQuotesAndKeepsPhones()
    {
        var output = new AnalysisOutput(
            [],
            [new AnalysisTable("Лиды", ["Имя", "Контакт", "Потребность", "Сумма"], [
                [AnalysisCell.OfText("Айгерим"), AnalysisCell.OfText("+7 701 111 22 33"), AnalysisCell.OfText("Платье; M \"синее\""), AnalysisCell.OfNumber(15000)],
                [AnalysisCell.OfText("=HYPERLINK(\"x\")"), AnalysisCell.OfText("@bot"), AnalysisCell.OfText("—"), AnalysisCell.OfNumber(0)],
            ])],
            [],
            []);

        var bytes = AnalysisCsvExporter.Build(output);

        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n");
        Assert.Equal("Имя;Контакт;Потребность;Сумма", lines[0]);
        Assert.Equal("Айгерим;+7 701 111 22 33;\"Платье; M \"\"синее\"\"\";15000", lines[1]);
        Assert.StartsWith("\"'=HYPERLINK", lines[2], StringComparison.Ordinal);
        Assert.Contains(";'@bot;", lines[2], StringComparison.Ordinal);
    }

    private static async Task<BagdarDbContext> SeedAsync()
    {
        var db = Create(out var business);
        var customer = new Customer { Name = "Айгерим", Phone = "+77011112233" };
        var account = new ChannelAccount { Channel = Channel.Telegram, ExternalId = "bot" };
        var conversation = new Conversation { CustomerId = customer.Id, Channel = Channel.Telegram, ChannelAccountId = account.Id };
        db.AddRange(customer, account, conversation, new Lead
        {
            CustomerId = customer.Id,
            ConversationId = conversation.Id,
            Stage = LeadStage.HandedOff,
            Temperature = LeadTemperature.Hot,
            Need = "Пуховик M",
        });
        _ = business;
        await db.SaveChangesAsync();
        return db;
    }

    private static BagdarDbContext Create(out Business business)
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
