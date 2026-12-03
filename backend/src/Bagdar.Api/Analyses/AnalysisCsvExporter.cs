using System.Globalization;
using System.Text;
using Bagdar.Calc;

namespace Bagdar.Api.Analyses;

/// <summary>
/// Выгрузка подтверждённого результата в CSV (FR-1701): таблицы результата подряд, между ними пустая строка.
/// Разделитель «;» и UTF-8 с BOM — так файл открывается в Excel с русской локалью без мастера импорта.
/// </summary>
public static class AnalysisCsvExporter
{
    public const string ContentType = "text/csv";

    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static byte[] Build(AnalysisOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var metrics = output.Metrics.ToDictionary(m => m.Id);
        var csv = new StringBuilder();
        foreach (var table in output.Tables)
        {
            if (csv.Length > 0)
            {
                csv.Append("\r\n");
            }

            if (output.Tables.Count > 1)
            {
                csv.Append(Field(table.Title)).Append("\r\n");
            }

            csv.Append(string.Join(';', table.Columns.Select(Field))).Append("\r\n");
            foreach (var row in table.Rows)
            {
                csv.Append(string.Join(';', row.Select(c => Field(Cell(c, metrics))))).Append("\r\n");
            }
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    private static string Cell(AnalysisCell cell, Dictionary<string, Metric> metrics) =>
        cell.MetricId is { } id && metrics.TryGetValue(id, out var metric)
            ? metric.Value?.ToString(Ru) ?? metric.EmptyLabel ?? string.Empty
            : cell.Number?.ToString(Ru) ?? cell.Text ?? string.Empty;

    /// <summary>Поле CSV: в кавычках, если есть разделитель, кавычка или перенос строки.</summary>
    private static string Field(string value)
    {
        // «=», «@» и «+»/«-» перед не-цифрой Excel считает формулой; телефон «+7 701 …» и «-5» остаются как есть
        if (value.Length > 0 && (value[0] is '=' or '@' || (value[0] is '+' or '-' && value.Skip(1).Any(ch => !char.IsDigit(ch) && ch is not ' ' and not ',' and not '(' and not ')'))))
        {
            value = "'" + value;
        }

        return value.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }
}
