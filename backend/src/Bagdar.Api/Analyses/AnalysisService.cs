using System.Text.Json;
using Bagdar.Agent.Analysis;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Calc;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Analyses;

/// <summary>Готовый файл выгрузки.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// Результаты анализа и их проверка человеком (раздел 5.1): версии, input_hash, статусы,
/// подтверждение с чек-листом, серверный запрет скачивания, журнал.
/// </summary>
public sealed class AnalysisService(BagdarDbContext db, IEnumerable<IAnalysisTool> tools, AiJsonRunner ai)
{
    public const string ObjectType = "analysis_result";

    private static readonly OperationError NotFound =
        new(StatusCodes.Status404NotFound, ProblemCodes.NotFound, "Результат анализа не найден");

    public async Task<OperationResult<AnalysisResponse>> RunAsync(RunAnalysisRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tool = FindTool(request.Tool);
        if (tool is null)
        {
            return new OperationError(StatusCodes.Status501NotImplemented, ProblemCodes.NotImplemented,
                $"Инструмент {request.Tool} ещё не реализован");
        }

        var seriesId = Guid.CreateVersion7();
        var version = 1;
        if (request.PreviousId is { } previousId)
        {
            var previous = await db.AnalysisResults.AsNoTracking().FirstOrDefaultAsync(a => a.Id == previousId, ct);
            if (previous is null)
            {
                return NotFound;
            }

            if (previous.Tool != request.Tool)
            {
                return Invalid("previousId", "Новая версия должна быть того же инструмента");
            }

            seriesId = previous.SeriesId;
            version = await db.AnalysisResults.Where(a => a.SeriesId == seriesId).MaxAsync(a => a.Version, ct) + 1;
        }

        ToolRun run;
        try
        {
            run = await tool.RunAsync(request.Parameters, ct);
        }
        catch (AnalysisParametersException e)
        {
            return new OperationError(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed,
                "Параметры анализа не прошли проверку", e.Errors);
        }

        var result = new AnalysisResult
        {
            Tool = request.Tool,
            SeriesId = seriesId,
            Version = version,
            ParametersJson = run.ParametersJson,
            SourcesJson = JsonSerializer.Serialize(run.Sources, AnalysisJson.Options),
            InputHash = run.InputHash,
            FormulaVersion = CalcVersion.Formulas,
            ResultJson = JsonSerializer.Serialize(run.Output, AnalysisJson.Options),
            AiExplanationJson = run.Insights is { } task
                ? JsonSerializer.Serialize(await ExplainAsync(task, ct), AnalysisJson.Options)
                : null,
            CreatedByUserId = userId,
        };
        db.AnalysisResults.Add(result);
        Audit("analysis.created", result, userId);
        await db.SaveChangesAsync(ct);

        return await ToResponseAsync(result, true, ct);
    }

    public async Task<OperationResult<AnalysisResponse>> GetAsync(Guid id, CancellationToken ct)
    {
        var result = await db.AnalysisResults.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (result is null)
        {
            return NotFound;
        }

        return await ToResponseAsync(result, await CurrentHashAsync(result, ct) == result.InputHash, ct);
    }

    /// <summary>Последняя версия последнего анализа инструмента; null — анализ ещё не запускали.</summary>
    public async Task<AnalysisResponse?> LatestAsync(AnalysisTool tool, CancellationToken ct)
    {
        var result = await db.AnalysisResults.AsNoTracking()
            .Where(a => a.Tool == tool)
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Version)
            .FirstOrDefaultAsync(ct);
        return result is null ? null : await ToResponseAsync(result, await CurrentHashAsync(result, ct) == result.InputHash, ct);
    }

    /// <summary>Расчёт конкретной цифры (клик по числу, HR-5.1.7).</summary>
    public async Task<OperationResult<Metric>> ExplainAsync(Guid id, string metricId, CancellationToken ct)
    {
        var result = await db.AnalysisResults.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        var metric = result is null ? null : ReadOutput(result).Metrics.FirstOrDefault(m => m.Id == metricId);
        if (metric is null)
        {
            return new OperationError(StatusCodes.Status404NotFound, ProblemCodes.NotFound, "Метрика не найдена");
        }

        return metric;
    }

    public async Task<OperationResult<AnalysisResponse>> SubmitForReviewAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var result = await db.AnalysisResults.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (result is null)
        {
            return NotFound;
        }

        if (await CurrentHashAsync(result, ct) != result.InputHash)
        {
            return Stale(StatusCodes.Status409Conflict);
        }

        return await TransitionAsync(result, userId, "analysis.submitted_for_review", r => r.SubmitForReview(), ct);
    }

    public async Task<OperationResult<AnalysisResponse>> RequestChangesAsync(Guid id, string comment, Guid userId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(comment))
        {
            return Invalid("comment", "Напишите, что нужно исправить");
        }

        var result = await db.AnalysisResults.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (result is null)
        {
            return NotFound;
        }

        return await TransitionAsync(result, userId, "analysis.changes_requested", r => r.RequestChanges(comment.Trim()), ct);
    }

    /// <summary>Подтверждение: человек-владелец или маркетолог, полный чек-лист, актуальная версия (HR-5.1.4, HR-5.1.5).</summary>
    public async Task<OperationResult<AnalysisResponse>> ApproveAsync(
        Guid id, ApproveAnalysisRequest request, Guid userId, BusinessRole role, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Checklist is not { IsComplete: true })
        {
            return new OperationError(StatusCodes.Status400BadRequest, ProblemCodes.ChecklistIncomplete,
                "Перед подтверждением отметьте все пять пунктов чек-листа");
        }

        var result = await db.AnalysisResults.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (result is null)
        {
            return NotFound;
        }

        if (await CurrentHashAsync(result, ct) != result.InputHash)
        {
            return Stale(StatusCodes.Status409Conflict);
        }

        var checklist = request.Checklist;
        var outcome = await TransitionAsync(result, userId, "analysis.approved", r => r.Approve(checklist), ct, () =>
            db.Approvals.Add(new Approval
            {
                AnalysisResultId = result.Id,
                Version = result.Version,
                UserId = userId,
                Role = role,
                PeriodCorrect = checklist.PeriodCorrect,
                TotalsMatchSource = checklist.TotalsMatchSource,
                NoDuplicatesOrGaps = checklist.NoDuplicatesOrGaps,
                AssumptionsRecorded = checklist.AssumptionsRecorded,
                ConclusionsFollowFromNumbers = checklist.ConclusionsFollowFromNumbers,
                Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            }));
        return outcome;
    }

    /// <summary>Скачивание: только approved с совпадающим input_hash, иначе 403 (HR-5.1.3). Каждое скачивание — в журнал.</summary>
    public async Task<OperationResult<ExportFile>> ExportAsync(Guid id, string? format, Guid userId, CancellationToken ct)
    {
        var csv = string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase);
        if (!csv && !string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid("format", "Поддерживаются форматы xlsx и csv");
        }

        var result = await db.AnalysisResults.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (result is null)
        {
            return NotFound;
        }

        switch (ExportGate.Check(result, await CurrentHashAsync(result, ct)))
        {
            case ExportDenial.NotApproved:
                return new OperationError(StatusCodes.Status403Forbidden, ProblemCodes.NotApproved,
                    "Скачивание открыто только после подтверждения результата");
            case ExportDenial.Stale:
                return Stale(StatusCodes.Status403Forbidden);
            case ExportDenial.None:
                break;
        }

        var approval = await LoadApprovalAsync(result.Id, ct)
            ?? throw new InvalidOperationException($"У подтверждённого результата {result.Id} нет записи approvals");

        var content = csv ? AnalysisCsvExporter.Build(ReadOutput(result)) : AnalysisExcelExporter.Build(
            result,
            ReadOutput(result),
            ReadSources(result),
            new ExportReviewer(approval.UserName, approval.Role, approval.ApprovedAt, approval.Checklist, approval.Comment));

        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "analysis.exported",
            ObjectType = ObjectType,
            ObjectId = result.Id,
            AfterJson = JsonSerializer.Serialize(new { format = csv ? "csv" : "xlsx", result.Version, result.InputHash }, AnalysisJson.Options),
        });
        await db.SaveChangesAsync(ct);

        var fileName = $"bagdar-{result.Tool.ToString().ToLowerInvariant()}-v{result.Version}.{(csv ? "csv" : "xlsx")}";
        return new ExportFile(content, csv ? AnalysisCsvExporter.ContentType : AnalysisExcelExporter.ContentType, fileName);
    }

    /// <summary>Анализы, которые ждут проверки.</summary>
    /// <summary>
    /// Выводы подтверждённых анализов для контент-плана (FR-1101): последняя версия каждой серии, подтверждённая
    /// и с актуальными данными. Строки — проверенные выводы ИИ, а без них — строки таблиц результата.
    /// Пусто — подтверждённого анализа нет.
    /// </summary>
    public async Task<IReadOnlyList<string>> ApprovedFindingsAsync(CancellationToken ct)
    {
        var approved = await db.AnalysisResults.AsNoTracking()
            .Where(a => a.Status == AnalysisStatus.Approved
                && !db.AnalysisResults.Any(n => n.SeriesId == a.SeriesId && n.Version > a.Version))
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var lines = new List<string>();
        foreach (var result in approved)
        {
            if (ExportGate.Check(result, await CurrentHashAsync(result, ct)) != ExportDenial.None)
            {
                continue;
            }

            var title = ToolTitles.GetValueOrDefault(result.Tool, result.Tool.ToString());
            var insights = ReadExplanation(result)?.Insights ?? [];
            if (insights.Count > 0)
            {
                lines.AddRange(insights.Select(i => $"{title}: {i.Text}"));
                continue;
            }

            var output = ReadOutput(result);
            var metrics = output.Metrics.ToDictionary(m => m.Id);
            foreach (var table in output.Tables)
            {
                foreach (var row in table.Rows.Take(MaxFindingRows))
                {
                    var cells = row.Select((cell, i) => (Column: i < table.Columns.Count ? table.Columns[i] : string.Empty, Value: CellText(cell, metrics)))
                        .Where(c => c.Value is not null)
                        .Select(c => $"{c.Column} {c.Value}".Trim());
                    lines.Add($"{title}, {table.Title}: {string.Join("; ", cells)}");
                }
            }
        }

        return lines;
    }

    /// <summary>
    /// Цифры для Помощника (FR-1401): последняя версия каждого инструмента с её статусом, метрики «название = значение»
    /// и выводы подтверждённых анализов. Числа берутся из сохранённого расчёта, модель их не пересчитывает.
    /// </summary>
    public async Task<IReadOnlyList<string>> MetricsDigestAsync(CancellationToken ct)
    {
        var latest = await db.AnalysisResults.AsNoTracking()
            .Where(a => !db.AnalysisResults.Any(n => n.SeriesId == a.SeriesId && n.Version > a.Version))
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var lines = new List<string>();
        foreach (var result in latest.GroupBy(a => a.Tool).Select(g => g.First()))
        {
            var title = ToolTitles.GetValueOrDefault(result.Tool, result.Tool.ToString());
            var status = result.Status == AnalysisStatus.Approved ? "подтверждён специалистом" : "черновик, специалист не проверил";
            var header = $"{title} (версия {result.Version}, {status}, от {result.CreatedAt:dd.MM.yyyy})";
            var output = ReadOutput(result);
            var metrics = output.Metrics.ToDictionary(m => m.Id);
            foreach (var metric in output.Metrics.Take(MaxDigestMetrics))
            {
                var name = metric.Formula.Split(" = ", 2)[0];
                var value = CellText(new AnalysisCell(null, null, metric.Id), metrics) ?? "нет данных";
                lines.Add($"{header}: {name} = {value}");
            }

            if (result.Status == AnalysisStatus.Approved)
            {
                lines.AddRange((ReadExplanation(result)?.Insights ?? []).Select(i => $"{header}, вывод: {i.Text}"));
            }
        }

        return lines;
    }

    private const int MaxDigestMetrics = 15;

    private const int MaxFindingRows = 10;

    private static readonly Dictionary<AnalysisTool, string> ToolTitles = new()
    {
        [AnalysisTool.Market] = "Анализ рынка",
        [AnalysisTool.UnitEconomics] = "Рентабельность и оффер",
        [AnalysisTool.Competitors] = "Конкуренты",
        [AnalysisTool.Sales] = "Анализ продаж",
        [AnalysisTool.Partners] = "Партнёры",
        [AnalysisTool.Segments] = "Аудитория и сегменты",
        [AnalysisTool.CpaReport] = "Отчёт CPA",
        [AnalysisTool.Leads] = "Выгрузка лидов",
    };

    private static string? CellText(AnalysisCell cell, Dictionary<string, Metric> metrics)
    {
        if (cell.MetricId is { } id)
        {
            return metrics.TryGetValue(id, out var metric)
                ? metric.DisplayValue is { } v
                    ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) + metric.Unit switch
                    {
                        MetricUnit.Money => " ₸",
                        MetricUnit.Share or MetricUnit.Percent => " %",
                        _ => string.Empty,
                    }
                    : metric.EmptyLabel
                : null;
        }

        return cell.Text ?? cell.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<ReviewQueueItem>> ReviewQueueAsync(CancellationToken ct) =>
        await db.AnalysisResults.AsNoTracking()
            .Where(a => a.Status == AnalysisStatus.InReview)
            .OrderBy(a => a.CreatedAt)
            .Select(a => new ReviewQueueItem(a.Id, a.Tool, a.Version, a.Status, a.CreatedAt))
            .ToListAsync(ct);

    private static OperationError Invalid(string field, string message) =>
        new(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, "Данные запроса не прошли проверку",
            new Dictionary<string, string[]> { [field] = [message] });

    private static OperationError Stale(int status) =>
        new(status, ProblemCodes.ApprovalStale,
            "Данные изменились после расчёта: пересчитайте анализ, новая версия проходит проверку заново");

    /// <summary>Выводы ИИ по готовому расчёту (FR-506, FR-705): числа и ссылки проверяет сервер, один повтор.</summary>
    private async Task<AnalysisExplanation> ExplainAsync(InsightsTask task, CancellationToken ct)
    {
        var outcome = await ai.RunAsync(
            "analysis_explain",
            AnalysisInsights.Messages(task),
            output =>
            {
                var check = AnalysisInsights.Check(output, task);
                return (check.Passed ? check.Insights : null, check.Errors);
            },
            (previous, errors) => AnalysisInsights.RetryMessages(task, previous, errors),
            ct);

        return new AnalysisExplanation(
            outcome.Value ?? [],
            task.Kinds.ToDictionary(k => k.Id, k => k.Title),
            task.Refs.ToDictionary(r => r.Id, r => r.Title),
            outcome.Failure,
            outcome.Model);
    }

    private static AnalysisExplanation? ReadExplanation(AnalysisResult result) =>
        result.AiExplanationJson is { } json ? JsonSerializer.Deserialize<AnalysisExplanation>(json, AnalysisJson.Options) : null;

    private static AnalysisOutput ReadOutput(AnalysisResult result) =>
        JsonSerializer.Deserialize<AnalysisOutput>(result.ResultJson, AnalysisJson.Options)
        ?? throw new InvalidOperationException($"Пустой результат анализа {result.Id}");

    private static List<AnalysisSource> ReadSources(AnalysisResult result) =>
        JsonSerializer.Deserialize<List<AnalysisSource>>(result.SourcesJson, AnalysisJson.Options) ?? [];

    private IAnalysisTool? FindTool(AnalysisTool tool) => tools.FirstOrDefault(t => t.Tool == tool);

    /// <summary>
    /// Хеш текущих данных для версии: null, если есть более новая версия или инструмент недоступен.
    /// Пересчитывает инструмент с сохранёнными параметрами на текущих данных.
    /// </summary>
    private async Task<string?> CurrentHashAsync(AnalysisResult result, CancellationToken ct)
    {
        var hasNewer = await db.AnalysisResults.AnyAsync(a => a.SeriesId == result.SeriesId && a.Version > result.Version, ct);
        var tool = FindTool(result.Tool);
        if (hasNewer || tool is null)
        {
            return null;
        }

        using var parameters = JsonDocument.Parse(result.ParametersJson);
        try
        {
            return (await tool.RunAsync(parameters.RootElement, ct)).InputHash;
        }
        catch (AnalysisParametersException)
        {
            return null;
        }
    }

    private async Task<OperationResult<AnalysisResponse>> TransitionAsync(
        AnalysisResult result, Guid userId, string action, Action<AnalysisResult> change, CancellationToken ct, Action? alsoAdd = null)
    {
        var before = result.Status;
        try
        {
            change(result);
        }
        catch (AnalysisStatusException e)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, e.Message);
        }

        alsoAdd?.Invoke();
        Audit(action, result, userId, before);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(result, true, ct);
    }

    private void Audit(string action, AnalysisResult result, Guid userId, AnalysisStatus? before = null) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = ObjectType,
            ObjectId = result.Id,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(new { status = before }, AnalysisJson.Options),
            AfterJson = JsonSerializer.Serialize(new { status = result.Status, result.Version, result.InputHash }, AnalysisJson.Options),
        });

    private async Task<ApprovalResponse?> LoadApprovalAsync(Guid resultId, CancellationToken ct) =>
        await db.Approvals.AsNoTracking()
            .Where(a => a.AnalysisResultId == resultId)
            .Join(db.Users, a => a.UserId, u => u.Id, (a, u) => new ApprovalResponse(
                a.UserId,
                u.Name,
                a.Role,
                a.CreatedAt,
                a.Version,
                new ReviewChecklist(a.PeriodCorrect, a.TotalsMatchSource, a.NoDuplicatesOrGaps, a.AssumptionsRecorded, a.ConclusionsFollowFromNumbers),
                a.Comment))
            .FirstOrDefaultAsync(ct);

    private async Task<AnalysisResponse> ToResponseAsync(AnalysisResult result, bool isCurrent, CancellationToken ct)
    {
        using var parameters = JsonDocument.Parse(result.ParametersJson);
        return new AnalysisResponse(
            result.Id,
            result.SeriesId,
            result.Version,
            result.Tool,
            result.Status,
            result.Status != AnalysisStatus.Approved,
            isCurrent,
            result.InputHash,
            result.FormulaVersion,
            parameters.RootElement.Clone(),
            ReadSources(result),
            ReadOutput(result),
            ReadExplanation(result),
            result.ReviewComment,
            result.Status == AnalysisStatus.Approved ? await LoadApprovalAsync(result.Id, ct) : null,
            result.CreatedAt);
    }
}
