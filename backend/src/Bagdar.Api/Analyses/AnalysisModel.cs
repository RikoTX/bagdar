using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bagdar.Calc;
using Bagdar.Domain.Analyses;

namespace Bagdar.Api.Analyses;

/// <summary>Ссылка на исходные данные результата.</summary>
/// <param name="Type">Тип источника: parameters, products, dataset и т. п.</param>
/// <param name="Description">Что это за данные, для человека.</param>
/// <param name="Id">Идентификатор записи, если источник — запись в базе.</param>
public sealed record AnalysisSource(string Type, string Description, Guid? Id);

/// <summary>Ячейка таблицы результата: текст, число или ссылка на метрику с объяснением.</summary>
public sealed record AnalysisCell(string? Text, decimal? Number, string? MetricId)
{
    public static AnalysisCell OfText(string text) => new(text, null, null);

    public static AnalysisCell OfNumber(decimal number) => new(null, number, null);

    public static AnalysisCell OfMetric(string metricId) => new(null, null, metricId);
}

/// <summary>Таблица результата.</summary>
public sealed record AnalysisTable(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<AnalysisCell>> Rows);

/// <summary>Результат расчёта: метрики с объяснением, таблицы, допущения и предупреждения.</summary>
public sealed record AnalysisOutput(
    IReadOnlyList<Metric> Metrics,
    IReadOnlyList<AnalysisTable> Tables,
    IReadOnlyList<string> Assumptions,
    IReadOnlyList<string> Warnings);

/// <summary>Итог запуска инструмента: всё, что сохраняется в версии результата.</summary>
public sealed record ToolRun(string ParametersJson, IReadOnlyList<AnalysisSource> Sources, string InputHash, AnalysisOutput Output);

/// <summary>Параметры запуска не прошли проверку.</summary>
public sealed class AnalysisParametersException(IDictionary<string, string[]> errors)
    : Exception("Параметры анализа не прошли проверку")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>Инструмент анализа: берёт параметры и текущие данные бизнеса, считает через Bagdar.Calc.</summary>
public interface IAnalysisTool
{
    AnalysisTool Tool { get; }

    /// <summary>
    /// Посчитать по параметрам и текущим данным. Тот же вызов с сохранёнными параметрами
    /// даёт хеш текущих данных для проверки актуальности подтверждения.
    /// </summary>
    /// <exception cref="AnalysisParametersException">Параметры не прошли проверку.</exception>
    Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken);
}

/// <summary>Сериализация результатов и расчёт input_hash.</summary>
public static class AnalysisJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>input_hash = SHA-256 от инструмента, версии формул, параметров и исходных данных (5.1, правило 1).</summary>
    public static string InputHash(AnalysisTool tool, object parameters, object data)
    {
        var canonical = JsonSerializer.Serialize(
            new { tool, formulaVersion = CalcVersion.Formulas, parameters, data },
            Options);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
