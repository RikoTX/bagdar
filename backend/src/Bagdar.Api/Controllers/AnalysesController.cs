using System.Text.Json;
using Bagdar.Api.Analyses;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Products;
using Bagdar.Api.Sales;
using Bagdar.Calc;
using Bagdar.Domain.Analyses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bagdar.Api.Controllers;

/// <summary>Загрузка таблиц продаж (6.5): файл, проверки строк, список загрузок и сводка для главной.</summary>
[Route("api/v1/datasets")]
[Authorize(Policy = Policies.RunAnalysis)]
public sealed class DatasetsController(SalesService sales, FluentValidation.IValidator<SaleRowsPatchRequest> rowsValidator) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SalesDatasetResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await sales.ListAsync(cancellationToken));

    /// <summary>
    /// Предпросмотр загрузки (FR-502): заголовки файла, предложенное сопоставление столбцов, строки с ошибками
    /// и их значения для исправления. Поля формы: file; mapping, fixes, excluded — как у загрузки. Ничего не сохраняет.
    /// </summary>
    [HttpPost("preview")]
    [RequestSizeLimit(SalesService.MaxFileBytes + 64 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<SalesPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> PreviewAsync(
        IFormFile? file, [FromForm] string? mapping, [FromForm] string? fixes, [FromForm] string? excluded, CancellationToken cancellationToken)
    {
        if (CheckFile(file) is { } fileError)
        {
            return Problem(fileError);
        }

        var options = ReadOptions(mapping, fixes, excluded);
        if (options.Error is { } error)
        {
            return Problem(error);
        }

        await using var content = file!.OpenReadStream();
        return Respond(await sales.PreviewAsync(content, file.FileName, mapping is null && fixes is null && excluded is null ? null : options.Value, cancellationToken));
    }

    /// <summary>
    /// Загрузка продаж из .xlsx или .csv до 10 МБ (FR-501) после подтверждения сопоставления (FR-502).
    /// Поля формы: file; mapping — JSON «поле → заголовок столбца», обязателен; fixes — JSON «номер строки → поле → значение»;
    /// excluded — JSON-массив номеров строк. Строки с ошибками, отменённые заказы и уже загруженные строки
    /// пропускаются и перечисляются в ответе с номером строки (FR-503).
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(SalesService.MaxFileBytes + 64 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<SalesUploadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> UploadAsync(
        IFormFile? file, [FromForm] string? mapping, [FromForm] string? fixes, [FromForm] string? excluded, CancellationToken cancellationToken)
    {
        if (CheckFile(file) is { } fileError)
        {
            return Problem(fileError);
        }

        var options = ReadOptions(mapping, fixes, excluded);
        if (options.Error is { } error)
        {
            return Problem(error);
        }

        await using var content = file!.OpenReadStream();
        return Respond(await sales.UploadAsync(content, file.FileName, options.Value!, CurrentUserId, cancellationToken));
    }

    /// <summary>Удалить загрузку вместе с её продажами.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await sales.DeleteAsync(id, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : NoContent();
    }

    /// <summary>Файл-пример продаж: format=xlsx (по умолчанию) или csv.</summary>
    [HttpGet("template")]
    [Produces(SalesTemplate.XlsxContentType, "text/csv")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public IActionResult Template([FromQuery] string? format) =>
        string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase)
            ? File(SalesTemplate.BuildCsv(), SalesTemplate.CsvContentType, "bagdar-prodazhi-primer.csv")
            : File(SalesTemplate.BuildXlsx(), SalesTemplate.XlsxContentType, "bagdar-prodazhi-primer.xlsx");

    /// <summary>
    /// Сводка продаж (FR-505) за days дней (7, 30, 90 или 365), заканчивая последней датой в данных,
    /// и сравнение с прошлым периодом той же длины. У каждой цифры — формула и входы.
    /// </summary>
    [HttpGet("summary")]
    [ProducesResponseType<SalesSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SummaryAsync([FromQuery] int days = 30, CancellationToken cancellationToken = default) =>
        Respond(await sales.SummaryAsync(days, cancellationToken));

    [HttpPut("{id:guid}/mapping")]
    public IActionResult Mapping(Guid id) => NotImplementedYet("API-ANALYSIS", "FR-502");

    /// <summary>Строки загрузки по порядку файла, страницами по limit (до 200).</summary>
    [HttpGet("{id:guid}/rows")]
    [ProducesResponseType<SaleRowsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RowsAsync(Guid id, [FromQuery] int offset = 0, [FromQuery] int limit = 50, CancellationToken cancellationToken = default) =>
        Respond(await sales.RowsAsync(id, offset, limit, cancellationToken));

    /// <summary>
    /// Исправить и исключить строки загрузки (FR-504). Данные анализа продаж меняются: подтверждённая версия
    /// становится неактуальной, «Пересчитать» создаёт новую версию на проверку.
    /// </summary>
    [HttpPatch("{id:guid}/rows")]
    [ProducesResponseType<SalesDatasetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UpdateRowsAsync(Guid id, SaleRowsPatchRequest request, CancellationToken cancellationToken)
    {
        var validation = await rowsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        return Respond(await sales.UpdateRowsAsync(id, request, CurrentUserId, cancellationToken));
    }

    private static OperationError? CheckFile(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return ProductsService.InvalidFile("Выберите файл .xlsx или .csv");
        }

        return file.Length > SalesService.MaxFileBytes ? ProductsService.InvalidFile("Файл больше 10 МБ. Разбейте продажи по месяцам") : null;
    }

    /// <summary>Решения человека из полей формы: сопоставление, исправленные значения и исключённые строки (JSON).</summary>
    private static OperationResult<SalesParseOptions> ReadOptions(string? mapping, string? fixes, string? excluded)
    {
        try
        {
            Dictionary<SalesField, string>? fields = null;
            if (!string.IsNullOrWhiteSpace(mapping))
            {
                fields = [];
                foreach (var (name, header) in JsonSerializer.Deserialize<Dictionary<string, string>>(mapping) ?? [])
                {
                    if (SalesService.ParseField(name) is not { } field)
                    {
                        return OperationError.Invalid("mapping", $"Неизвестное поле «{name}»");
                    }

                    if (!string.IsNullOrWhiteSpace(header))
                    {
                        fields[field] = header;
                    }
                }
            }

            Dictionary<int, IReadOnlyDictionary<SalesField, string>>? rowFixes = null;
            if (!string.IsNullOrWhiteSpace(fixes))
            {
                rowFixes = [];
                foreach (var (row, values) in JsonSerializer.Deserialize<Dictionary<int, Dictionary<string, string>>>(fixes) ?? [])
                {
                    var parsed = new Dictionary<SalesField, string>();
                    foreach (var (name, value) in values)
                    {
                        if (SalesService.ParseField(name) is not { } field)
                        {
                            return OperationError.Invalid("fixes", $"Неизвестное поле «{name}»");
                        }

                        parsed[field] = value ?? string.Empty;
                    }

                    rowFixes[row] = parsed;
                }
            }

            HashSet<int>? excludedRows = string.IsNullOrWhiteSpace(excluded)
                ? null
                : (JsonSerializer.Deserialize<int[]>(excluded) ?? []).ToHashSet();
            return new SalesParseOptions(fields, rowFixes, excludedRows);
        }
        catch (JsonException)
        {
            return OperationError.Invalid("mapping", "Сопоставление, исправления или исключённые строки переданы в неверном формате");
        }
    }
}

/// <summary>Инструменты анализа и проверка результатов человеком (5, 6.5–6.10).</summary>
[Route("api/v1/analyses")]
public sealed class AnalysesController(AnalysisService analyses) : ModuleControllerBase
{
    /// <summary>Запустить инструмент. Результат создаётся черновиком (draft).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> RunAsync(RunAnalysisRequest request, CancellationToken cancellationToken)
    {
        var result = await analyses.RunAsync(request, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Последняя версия анализа инструмента для экрана модуля. 204 — анализ ещё не запускали.</summary>
    [HttpGet("latest")]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LatestAsync([FromQuery] AnalysisTool tool, CancellationToken cancellationToken) =>
        await analyses.LatestAsync(tool, cancellationToken) is { } latest ? Ok(latest) : NoContent();

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await analyses.GetAsync(id, cancellationToken));

    /// <summary>Расчёт конкретной цифры: формула, входы с источниками, предупреждения.</summary>
    [HttpGet("{id:guid}/explain/{metricId}")]
    [ProducesResponseType<Metric>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ExplainAsync(Guid id, string metricId, CancellationToken cancellationToken) =>
        Respond(await analyses.ExplainAsync(id, metricId, cancellationToken));

    [HttpPost("{id:guid}/submit-review")]
    [Authorize(Policy = Policies.RunAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SubmitReviewAsync(Guid id, CancellationToken cancellationToken) =>
        Respond(await analyses.SubmitForReviewAsync(id, CurrentUserId, cancellationToken));

    [HttpPost("{id:guid}/request-changes")]
    [Authorize(Policy = Policies.ApproveAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RequestChangesAsync(Guid id, RequestChangesRequest request, CancellationToken cancellationToken) =>
        Respond(await analyses.RequestChangesAsync(id, request.Comment, CurrentUserId, cancellationToken));

    /// <summary>Подтвердить версию: владелец или маркетолог, все пять пунктов чек-листа, версия актуальна.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = Policies.ApproveAnalysis)]
    [ProducesResponseType<AnalysisResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ApproveAsync(Guid id, ApproveAnalysisRequest request, CancellationToken cancellationToken)
    {
        var role = User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли");
        return Respond(await analyses.ApproveAsync(id, request, CurrentUserId, role, cancellationToken));
    }

    /// <summary>Скачать подтверждённый результат. draft, in_review, needs_fix — 403 not_approved; данные изменились — 403 approval_stale.</summary>
    [HttpGet("{id:guid}/export")]
    [Authorize(Policy = Policies.DownloadAnalysis)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, AnalysisExcelExporter.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> ExportAsync(Guid id, [FromQuery] string? format, CancellationToken cancellationToken)
    {
        var result = await analyses.ExportAsync(id, format, CurrentUserId, cancellationToken);
        return result.Error is { } error
            ? Problem(error)
            : File(result.Value!.Content, result.Value.ContentType, result.Value.FileName);
    }

}

/// <summary>Всё, что ждёт проверки: анализы и действия (5).</summary>
[Route("api/v1/review-queue")]
public sealed class ReviewQueueController(
    AnalysisService analyses,
    Inbox.InboxService inbox,
    Crisis.CrisisService crisis) : ModuleControllerBase
{
    /// <summary>
    /// Анализы на проверке и неутверждённые действия агента. Действия — те же, что в GET /actions:
    /// черновики ответов из видимых диалогов, владельцу ещё и кризисные заявления.
    /// Каждый видит только то, что может утвердить: маркетолог — анализы, менеджер — действия агента.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewReviewQueue)]
    [ProducesResponseType<ReviewQueueResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken)
    {
        var role = User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли");
        var viewer = new Inbox.InboxViewer(CurrentUserId, role);
        return Ok(new ReviewQueueResponse(
            Policies.Allows(Policies.ApproveAnalysis, role) ? await analyses.ReviewQueueAsync(cancellationToken) : [],
            Policies.Allows(Policies.ReplyToCustomer, role) ? await ActionsController.PendingAsync(inbox, crisis, null, viewer, cancellationToken) : []));
    }
}

/// <summary>
/// Очередь подтверждения исходящих действий (5.2). Черновики ответов агента клиентам утверждают люди
/// с доступом к диалогу (продавец — свои и неназначенные). Кризисные заявления — только владелец (6.13).
/// Денежные действия появятся позже.
/// </summary>
[Route("api/v1/actions")]
[Authorize(Policy = Policies.ReplyToCustomer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ActionsController(
    Inbox.InboxService inbox,
    Crisis.CrisisService crisis,
    FluentValidation.IValidator<ApproveActionRequest> approveValidator) : ModuleControllerBase
{
    /// <summary>Неутверждённые черновики агента: все видимые или одного диалога. Владелец видит и кризисные заявления.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ActionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] Guid? conversationId, CancellationToken cancellationToken)
    {
        return Ok(await PendingAsync(inbox, crisis, conversationId, Viewer(), cancellationToken));
    }

    /// <summary>Неутверждённые действия, которые видит человек: черновики видимых диалогов, владельцу — и кризисные заявления.</summary>
    internal static async Task<IReadOnlyList<ActionResponse>> PendingAsync(
        Inbox.InboxService inbox, Crisis.CrisisService crisis, Guid? conversationId, Inbox.InboxViewer viewer, CancellationToken cancellationToken)
    {
        var drafts = await inbox.DraftsAsync(conversationId, viewer, cancellationToken);
        if (conversationId is not null || viewer.Role != Domain.Members.BusinessRole.Owner)
        {
            return drafts;
        }

        var statements = await crisis.PendingAsync(cancellationToken);
        return drafts.Concat(statements).OrderByDescending(a => a.CreatedAt).ToList();
    }

    /// <summary>
    /// Утвердить, можно с правкой текста (HR-5.2.1). Ответ клиенту уходит в канал. Кризисное заявление
    /// утверждает только владелец, без пустых полей и смешения стратегий (FR-1306); публикует его человек сам.
    /// </summary>
    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<ActionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway, "application/problem+json")]
    public async Task<IActionResult> ApproveAsync(Guid id, ApproveActionRequest request, CancellationToken cancellationToken)
    {
        var validation = await approveValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        if (await crisis.IsStatementAsync(id, cancellationToken))
        {
            return Respond(await crisis.ApproveStatementAsync(id, request.Text, Viewer(), cancellationToken));
        }

        return Respond(await inbox.ApproveDraftAsync(id, request.Text, Viewer(), cancellationToken));
    }

    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType<ActionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RejectAsync(Guid id, CancellationToken cancellationToken) =>
        await crisis.IsStatementAsync(id, cancellationToken)
            ? Respond(await crisis.RejectStatementAsync(id, Viewer(), cancellationToken))
            : Respond(await inbox.RejectDraftAsync(id, Viewer(), cancellationToken));

    private Inbox.InboxViewer Viewer() =>
        new(CurrentUserId, User.GetRole() ?? throw new InvalidOperationException("В сессии нет роли"));
}
