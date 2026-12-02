using System.Text.Json;
using Bagdar.Api.Analyses;
using Bagdar.Calc.Formulas;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Members;
using ClosedXML.Excel;

namespace Bagdar.Api.Tests;

/// <summary>Проверка человеком (5.1): статусы, чек-лист, запрет скачивания, input_hash, выгрузка .xlsx.</summary>
public class AnalysisReviewTests
{
    private static readonly ReviewChecklist FullChecklist = new(true, true, true, true, true);

    [Fact]
    public void NewResultIsDraftAndExportIsNotApproved()
    {
        var result = NewResult();

        Assert.Equal(AnalysisStatus.Draft, result.Status);
        Assert.Equal(ExportDenial.NotApproved, ExportGate.Check(result, result.InputHash));
    }

    [Fact]
    public void InReviewExportIsNotApproved()
    {
        // AC-02: экспорт для draft и in_review → 403 not_approved.
        var result = NewResult();
        result.SubmitForReview();

        Assert.Equal(ExportDenial.NotApproved, ExportGate.Check(result, result.InputHash));
    }

    [Fact]
    public void ApprovedWithSameHashCanBeExported()
    {
        var result = Approved();

        Assert.Equal(ExportDenial.None, ExportGate.Check(result, result.InputHash));
    }

    [Fact]
    public void ChangedDataMakesApprovalStale()
    {
        // AC-03: изменение данных снимает подтверждение — экспорт снова 403.
        var result = Approved();

        Assert.Equal(ExportDenial.Stale, ExportGate.Check(result, "другой-хеш"));
        Assert.Equal(ExportDenial.Stale, ExportGate.Check(result, null));
    }

    [Fact]
    public void ApproveRequiresAllFiveChecklistItems()
    {
        var result = NewResult();
        result.SubmitForReview();

        Assert.Throws<InvalidOperationException>(() => result.Approve(FullChecklist with { AssumptionsRecorded = false }));
        Assert.Equal(AnalysisStatus.InReview, result.Status);
    }

    [Fact]
    public void ApproveOnlyFromReview()
    {
        var result = NewResult();

        Assert.Throws<AnalysisStatusException>(() => result.Approve(FullChecklist));
    }

    [Fact]
    public void RequestChangesMovesToNeedsFixAndBlocksResubmit()
    {
        var result = NewResult();
        result.SubmitForReview();
        result.RequestChanges("Сверить средний чек");

        Assert.Equal(AnalysisStatus.NeedsFix, result.Status);
        Assert.Equal("Сверить средний чек", result.ReviewComment);
        Assert.Throws<AnalysisStatusException>(result.SubmitForReview);
    }

    [Fact]
    public void InputHashDependsOnDataAndParameters()
    {
        var parameters = new { samPercent = 30 };
        var products = new[] { new { Price = 15_000, DirectCost = 9_000 } };
        var changed = new[] { new { Price = 16_000, DirectCost = 9_000 } };

        var hash = AnalysisJson.InputHash(AnalysisTool.UnitEconomics, parameters, products);

        Assert.Equal(hash, AnalysisJson.InputHash(AnalysisTool.UnitEconomics, parameters, products));
        Assert.NotEqual(hash, AnalysisJson.InputHash(AnalysisTool.UnitEconomics, parameters, changed));
        Assert.NotEqual(hash, AnalysisJson.InputHash(AnalysisTool.UnitEconomics, new { samPercent = 31 }, products));
        Assert.NotEqual(hash, AnalysisJson.InputHash(AnalysisTool.Market, parameters, products));
        Assert.Equal(64, hash.Length);
    }

    [Fact]
    public void ExcelContainsDataFormulasReviewerDateAndVersion()
    {
        // FR-1702: данные, формулы и допущения, имя проверяющего, дата и версия.
        var result = Approved();
        var tam = AudienceMetrics.Tam("market.tam", new(100_000, "параметр"), new(3, "параметр"), new(15_000, "параметр"));
        var output = new AnalysisOutput(
            [tam],
            [new AnalysisTable("Рынок", ["Ниша", "TAM"], [[AnalysisCell.OfText("Одежда"), AnalysisCell.OfMetric(tam.Id)]])],
            ["Оценка пользователя"],
            []);
        var reviewer = new ExportReviewer("Айгерим", BusinessRole.Marketer, new DateTimeOffset(2026, 12, 2, 10, 30, 0, TimeSpan.Zero), FullChecklist, null);

        var bytes = AnalysisExcelExporter.Build(result, output, [new AnalysisSource("parameters", "Параметры рынка", null)], reviewer);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Результат");
        Assert.Equal("Одежда", sheet.Cell(3, 1).GetString());
        Assert.Equal(4_500_000_000d, sheet.Cell(3, 2).GetDouble());
        Assert.Equal("TAM = Покупатели × Покупок в год × Чек", workbook.Worksheet("Расчёт").Cell(2, 3).GetString());
        Assert.Equal("Оценка пользователя", workbook.Worksheet("Допущения").Cell(2, 1).GetString());

        var review = workbook.Worksheet("Проверка").RangeUsed()!.Rows()
            .ToDictionary(r => r.Cell(1).GetString(), r => r.Cell(2).GetString());
        Assert.Equal("Айгерим", review["Проверил"]);
        Assert.Equal("02.12.2026 10:30", review["Дата подтверждения (UTC)"]);
        Assert.Equal("1", review["Версия"]);
        Assert.Equal(result.InputHash, review["input_hash"]);
    }

    private static AnalysisResult NewResult() => new()
    {
        Tool = AnalysisTool.Market,
        SeriesId = Guid.CreateVersion7(),
        Version = 1,
        ParametersJson = "{}",
        SourcesJson = "[]",
        InputHash = AnalysisJson.InputHash(AnalysisTool.Market, new { }, new { }),
        FormulaVersion = Calc.CalcVersion.Formulas,
        ResultJson = JsonSerializer.Serialize(new AnalysisOutput([], [], [], []), AnalysisJson.Options),
    };

    private static AnalysisResult Approved()
    {
        var result = NewResult();
        result.SubmitForReview();
        result.Approve(FullChecklist);
        return result;
    }
}
