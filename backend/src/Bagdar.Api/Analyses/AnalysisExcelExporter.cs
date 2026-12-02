using System.Globalization;
using Bagdar.Calc;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Members;
using ClosedXML.Excel;

namespace Bagdar.Api.Analyses;

/// <summary>Кто и когда подтвердил версию — для листа «Проверка».</summary>
public sealed record ExportReviewer(string Name, BusinessRole Role, DateTimeOffset ApprovedAt, ReviewChecklist Checklist, string? Comment);

/// <summary>
/// Выгрузка подтверждённого результата в .xlsx (FR-1701, FR-1702):
/// данные, формулы и допущения, имя проверяющего, дата и версия.
/// </summary>
public static class AnalysisExcelExporter
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static byte[] Build(AnalysisResult result, AnalysisOutput output, IReadOnlyList<AnalysisSource> sources, ExportReviewer reviewer)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(reviewer);

        using var workbook = new XLWorkbook();
        var metrics = output.Metrics.ToDictionary(m => m.Id);

        WriteResult(workbook.AddWorksheet("Результат"), output, metrics);
        WriteInputs(workbook.AddWorksheet("Расчёт"), output, sources);
        WriteAssumptions(workbook.AddWorksheet("Допущения"), output);
        WriteReview(workbook.AddWorksheet("Проверка"), result, reviewer);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteResult(IXLWorksheet sheet, AnalysisOutput output, Dictionary<string, Metric> metrics)
    {
        var row = 1;
        foreach (var table in output.Tables)
        {
            sheet.Cell(row, 1).Value = table.Title;
            sheet.Cell(row, 1).Style.Font.Bold = true;
            row++;

            for (var c = 0; c < table.Columns.Count; c++)
            {
                sheet.Cell(row, c + 1).Value = table.Columns[c];
                sheet.Cell(row, c + 1).Style.Font.Bold = true;
            }

            row++;
            foreach (var cells in table.Rows)
            {
                for (var c = 0; c < cells.Count; c++)
                {
                    WriteCell(sheet.Cell(row, c + 1), cells[c], metrics);
                }

                row++;
            }

            row++;
        }

        sheet.Columns().AdjustToContents();
    }

    private static void WriteCell(IXLCell cell, AnalysisCell value, Dictionary<string, Metric> metrics)
    {
        if (value.MetricId is { } id && metrics.TryGetValue(id, out var metric))
        {
            WriteMetricValue(cell, metric);
        }
        else if (value.Number is { } number)
        {
            cell.Value = number;
            cell.Style.NumberFormat.Format = "#,##0";
        }
        else
        {
            cell.Value = value.Text ?? string.Empty;
        }
    }

    private static void WriteMetricValue(IXLCell cell, Metric metric)
    {
        if (metric.DisplayValue is not { } shown)
        {
            cell.Value = metric.EmptyLabel ?? MetricLabels.NoData;
            return;
        }

        cell.Value = shown;
        cell.Style.NumberFormat.Format = metric.Unit switch
        {
            MetricUnit.Money => "#,##0",
            MetricUnit.Percent or MetricUnit.Share => "0.0\" %\"",
            _ => "0.0",
        };
    }

    private static void WriteInputs(IXLWorksheet sheet, AnalysisOutput output, IReadOnlyList<AnalysisSource> sources)
    {
        string[] header = ["Метрика", "Значение", "Формула", "Вход", "Значение входа", "Источник", "Предупреждения"];
        for (var c = 0; c < header.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = header[c];
            sheet.Cell(1, c + 1).Style.Font.Bold = true;
        }

        var row = 2;
        foreach (var metric in output.Metrics)
        {
            sheet.Cell(row, 1).Value = metric.Id;
            WriteMetricValue(sheet.Cell(row, 2), metric);
            sheet.Cell(row, 3).Value = metric.Formula;
            sheet.Cell(row, 7).Value = string.Join("; ", metric.Warnings);
            foreach (var input in metric.Inputs)
            {
                sheet.Cell(row, 4).Value = input.Name;
                if (input.Value is { } v)
                {
                    sheet.Cell(row, 5).Value = v;
                }
                else
                {
                    sheet.Cell(row, 5).Value = MetricLabels.NoData;
                }

                sheet.Cell(row, 6).Value = input.Source;
                row++;
            }

            if (metric.Inputs.Count == 0)
            {
                row++;
            }
        }

        row++;
        sheet.Cell(row, 1).Value = "Исходные данные";
        sheet.Cell(row, 1).Style.Font.Bold = true;
        foreach (var source in sources)
        {
            row++;
            sheet.Cell(row, 1).Value = source.Type;
            sheet.Cell(row, 3).Value = source.Description;
        }

        sheet.Columns().AdjustToContents();
    }

    private static void WriteAssumptions(IXLWorksheet sheet, AnalysisOutput output)
    {
        var row = 1;
        sheet.Cell(row++, 1).Value = "Допущения";
        foreach (var assumption in output.Assumptions)
        {
            sheet.Cell(row++, 1).Value = assumption;
        }

        row++;
        sheet.Cell(row++, 1).Value = "Предупреждения";
        foreach (var warning in output.Warnings)
        {
            sheet.Cell(row++, 1).Value = warning;
        }

        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Columns().AdjustToContents();
    }

    private static void WriteReview(IXLWorksheet sheet, AnalysisResult result, ExportReviewer reviewer)
    {
        (string Label, string Value)[] rows =
        [
            ("Статус", "Подтверждено"),
            ("Инструмент", result.Tool.ToString()),
            ("Версия", result.Version.ToString(Ru)),
            ("Проверил", reviewer.Name),
            ("Роль", reviewer.Role.ToString()),
            ("Дата подтверждения (UTC)", reviewer.ApprovedAt.UtcDateTime.ToString("dd.MM.yyyy HH:mm", Ru)),
            ("Версия формул", result.FormulaVersion),
            ("input_hash", result.InputHash),
            ("Период данных верный", Mark(reviewer.Checklist.PeriodCorrect)),
            ("Суммы сходятся с источником", Mark(reviewer.Checklist.TotalsMatchSource)),
            ("Нет дублей и пропусков", Mark(reviewer.Checklist.NoDuplicatesOrGaps)),
            ("Допущения записаны", Mark(reviewer.Checklist.AssumptionsRecorded)),
            ("Выводы следуют из цифр", Mark(reviewer.Checklist.ConclusionsFollowFromNumbers)),
            ("Комментарий", reviewer.Comment ?? string.Empty),
        ];

        for (var i = 0; i < rows.Length; i++)
        {
            sheet.Cell(i + 1, 1).Value = rows[i].Label;
            sheet.Cell(i + 1, 1).Style.Font.Bold = true;
            sheet.Cell(i + 1, 2).Value = rows[i].Value;
        }

        sheet.Columns().AdjustToContents();
    }

    private static string Mark(bool done) => done ? "да" : "нет";
}
