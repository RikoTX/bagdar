using System.Text.Json;
using Bagdar.Api.Analyses;

namespace Bagdar.Api.Tests;

/// <summary>Анализ рынка (FR-601, FR-602): источник данных обязателен и виден у каждого входа TAM, SAM, SOM.</summary>
public class MarketToolTests
{
    private static readonly MarketTool Tool = new(new MarketParametersValidator());

    private static JsonElement Parameters(string? source) => JsonSerializer.SerializeToElement(new
    {
        niche = "Детская одежда",
        city = "Алматы",
        buyers = 1000,
        purchasesPerYear = 4,
        averageCheck = 10000,
        samPercent = 50,
        somPercent = 10,
        source,
    });

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task SourceIsRequired(string? source)
    {
        var e = await Assert.ThrowsAsync<AnalysisParametersException>(() => Tool.RunAsync(Parameters(source), CancellationToken.None));

        Assert.Contains("Source", e.Errors.Keys);
    }

    [Fact]
    public async Task EveryInputShowsTheSource()
    {
        var run = await Tool.RunAsync(Parameters("опрос клиентов, ноябрь 2026"), CancellationToken.None);

        var tam = run.Output.Metrics.Single(m => m.Id == "market.tam");
        Assert.Equal(40_000_000m, tam.Value);
        Assert.All(tam.Inputs, i => Assert.Contains("опрос клиентов, ноябрь 2026", i.Source, StringComparison.Ordinal));
        Assert.Equal(2_000_000m, run.Output.Metrics.Single(m => m.Id == "market.som").Value);
        Assert.Contains(run.Output.Assumptions, a => a.Contains("опрос клиентов", StringComparison.Ordinal));
    }
}
