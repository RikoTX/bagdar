using System.Text.Json;
using Bagdar.Calc;
using Bagdar.Calc.Formulas;
using Bagdar.Domain.Analyses;
using FluentValidation;

namespace Bagdar.Api.Analyses;

/// <summary>Параметры анализа рынка (FR-601). Доли — в процентах. Source — откуда оценки, обязателен (FR-602).</summary>
public sealed record MarketParameters(
    string Niche,
    string City,
    long Buyers,
    decimal PurchasesPerYear,
    long AverageCheck,
    decimal SamPercent,
    decimal SomPercent,
    string Source);

public sealed class MarketParametersValidator : AbstractValidator<MarketParameters>
{
    public MarketParametersValidator()
    {
        RuleFor(p => p.Niche).NotEmpty().WithMessage("Укажите нишу").MaximumLength(200);
        RuleFor(p => p.City).NotEmpty().WithMessage("Укажите город").MaximumLength(100);
        RuleFor(p => p.Buyers).GreaterThan(0).WithMessage("Число покупателей должно быть больше нуля");
        RuleFor(p => p.PurchasesPerYear).GreaterThan(0).WithMessage("Покупок в год должно быть больше нуля");
        RuleFor(p => p.AverageCheck).GreaterThan(0).WithMessage("Средний чек должен быть больше нуля");
        RuleFor(p => p.SamPercent).InclusiveBetween(0, 100).WithMessage("Доля SAM — от 0 до 100 %");
        RuleFor(p => p.SomPercent).InclusiveBetween(0, 100).WithMessage("Доля SOM — от 0 до 100 %");
        RuleFor(p => p.Source)
            .NotEmpty().WithMessage("Укажите источник данных: откуда число покупателей, покупки в год и средний чек")
            .MaximumLength(500);
    }
}

/// <summary>Анализ рынка (6.6): TAM, SAM, SOM в тенге в год. Все данные — параметры пользователя.</summary>
public sealed class MarketTool(IValidator<MarketParameters> validator) : IAnalysisTool
{
    public AnalysisTool Tool => AnalysisTool.Market;

    public Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var p = ToolParameters.Parse(parameters, validator);

        var source = p.Source.Trim();
        var tam = AudienceMetrics.Tam(
            "market.tam",
            new CalcInput(p.Buyers, $"параметр: число покупателей; источник: {source}"),
            new CalcInput(p.PurchasesPerYear, $"параметр: покупок в год; источник: {source}"),
            new CalcInput(p.AverageCheck, $"параметр: средний чек; источник: {source}"));
        var sam = AudienceMetrics.Sam("market.sam", tam.AsInput("расчёт: TAM"), new CalcInput(p.SamPercent / 100, $"параметр: доля SAM; источник: {source}"));
        var som = AudienceMetrics.Som("market.som", sam.AsInput("расчёт: SAM"), new CalcInput(p.SomPercent / 100, $"параметр: доля SOM; источник: {source}"));

        var output = new AnalysisOutput(
            [tam, sam, som],
            [
                new AnalysisTable(
                    "Рынок, ₸ в год",
                    ["Ниша", "Город", "TAM", "SAM", "SOM"],
                    [[AnalysisCell.OfText(p.Niche), AnalysisCell.OfText(p.City), AnalysisCell.OfMetric(tam.Id), AnalysisCell.OfMetric(sam.Id), AnalysisCell.OfMetric(som.Id)]]),
            ],
            [
                "Число покупателей, покупок в год, средний чек и доли SAM и SOM — оценка пользователя, а не данные системы",
                $"Источник данных: {source}",
                "SAM — доля TAM, которую бизнес может обслужить; SOM — доля SAM, которую реально получить",
            ],
            []);

        var json = JsonSerializer.Serialize(p, AnalysisJson.Options);
        return Task.FromResult(new ToolRun(
            json,
            [new AnalysisSource("parameters", $"Параметры рынка, введённые пользователем; источник: {source}", null)],
            AnalysisJson.InputHash(Tool, p, new { }),
            output));
    }
}

/// <summary>Разбор и проверка параметров инструмента.</summary>
internal static class ToolParameters
{
    public static T Parse<T>(JsonElement parameters, IValidator<T> validator)
        where T : class
    {
        T? value;
        try
        {
            value = parameters.ValueKind == JsonValueKind.Object
                ? parameters.Deserialize<T>(AnalysisJson.Options)
                : null;
        }
        catch (JsonException)
        {
            value = null;
        }

        if (value is null)
        {
            throw new AnalysisParametersException(new Dictionary<string, string[]>
            {
                ["parameters"] = ["Параметры анализа не заполнены или заполнены неверно"],
            });
        }

        var validation = validator.Validate(value);
        if (!validation.IsValid)
        {
            throw new AnalysisParametersException(validation.ToDictionary());
        }

        return value;
    }
}
