using System.Text.Json;
using Bagdar.Calc;
using Bagdar.Calc.Formulas;
using Bagdar.Domain.Analyses;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Analyses;

/// <summary>
/// Рентабельность по товарам (6.10, FR-1001): прибыль с продажи, маржа, предельный CPA.
/// Данные — активные товары бизнеса; изменение цены или затрат меняет input_hash.
/// </summary>
public sealed class UnitEconomicsTool(BagdarDbContext db) : IAnalysisTool
{
    public const string NoProductsWarning = "Нет активных товаров: добавьте товары с ценой и прямыми затратами в профиле бизнеса";

    public AnalysisTool Tool => AnalysisTool.UnitEconomics;

    public async Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var products = await db.Products
            .AsNoTracking()
            .Where(p => p.Active)
            .OrderBy(p => p.Name).ThenBy(p => p.Variant).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Name, p.Variant, p.Price, p.DirectCost })
            .ToListAsync(cancellationToken);

        var metrics = new List<Metric>();
        var rows = new List<IReadOnlyList<AnalysisCell>>();
        foreach (var product in products)
        {
            var title = product.Variant is null ? product.Name : $"{product.Name} ({product.Variant})";
            var source = $"товар: {title}";
            var key = product.Id.ToString("N");

            var margin = UnitEconomics.Margin($"margin.{key}", new CalcInput(product.Price, source), new CalcInput(product.DirectCost, source));
            var profit = UnitEconomics.ProfitPerSale($"profit.{key}", new CalcInput(product.Price, source), margin.AsInput($"расчёт: маржа, {title}"));
            metrics.Add(margin);
            metrics.Add(profit);
            rows.Add(
            [
                AnalysisCell.OfText(title),
                AnalysisCell.OfNumber(product.Price),
                AnalysisCell.OfNumber(product.DirectCost),
                AnalysisCell.OfMetric(profit.Id),
                AnalysisCell.OfMetric(margin.Id),
                AnalysisCell.OfMetric(profit.Id),
            ]);
        }

        var output = new AnalysisOutput(
            metrics,
            [new AnalysisTable("Рентабельность по товарам", ["Товар", "Цена, ₸", "Прямые затраты, ₸", "Прибыль с продажи, ₸", "Маржа", "Предельный CPA, ₸"], rows)],
            [
                "Прибыль с продажи считается по цене товара без скидок и акций",
                "Предельный CPA равен прибыли с первой продажи; повторные покупки не учтены",
            ],
            products.Count == 0 ? [NoProductsWarning] : []);

        var empty = new { };
        return new ToolRun(
            JsonSerializer.Serialize(empty, AnalysisJson.Options),
            products.Select(p => new AnalysisSource("product", p.Variant is null ? p.Name : $"{p.Name} ({p.Variant})", p.Id)).ToList(),
            AnalysisJson.InputHash(Tool, empty, products),
            output);
    }
}
