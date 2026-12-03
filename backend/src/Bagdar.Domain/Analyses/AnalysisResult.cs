using Bagdar.Domain.Common;

namespace Bagdar.Domain.Analyses;

/// <summary>Инструмент анализа (раздел 10, POST /analyses).</summary>
public enum AnalysisTool
{
    Sales,
    Market,
    Competitors,
    Partners,
    Segments,
    UnitEconomics,
    CpaReport,

    /// <summary>Выгрузка списка лидов (FR-308): скачать можно только после подтверждения.</summary>
    Leads,
}

/// <summary>Статус результата анализа (5.1).</summary>
public enum AnalysisStatus
{
    /// <summary>Черновик ИИ: расчёт и объяснение готовы, скачивание закрыто.</summary>
    Draft,

    /// <summary>На проверке: специалист сверяет данные и расчёты.</summary>
    InReview,

    /// <summary>Нужны исправления: результат строится заново новой версией.</summary>
    NeedsFix,

    /// <summary>Подтверждено: записаны специалист, дата и версия. Скачивание открыто.</summary>
    Approved,
}

/// <summary>Попытка сменить статус результата в неподходящем состоянии.</summary>
public sealed class AnalysisStatusException(AnalysisStatus current, string action)
    : InvalidOperationException($"Нельзя выполнить «{action}» для результата в статусе {current}")
{
    public AnalysisStatus Current { get; } = current;
}

/// <summary>
/// Версия результата анализа (9.3, analysis_results). Версии одного анализа связаны <see cref="SeriesId"/>.
/// Любое изменение данных или параметров создаёт новую версию в статусе draft; подтверждение не переносится (5.1).
/// </summary>
public sealed class AnalysisResult : BusinessEntity
{
    public AnalysisTool Tool { get; set; }

    /// <summary>Общий идентификатор всех версий одного анализа.</summary>
    public Guid SeriesId { get; set; }

    /// <summary>Номер версии в серии, с 1.</summary>
    public int Version { get; set; }

    /// <summary>Параметры запуска (JSON).</summary>
    public required string ParametersJson { get; set; }

    /// <summary>Ссылки на исходные данные (JSON).</summary>
    public required string SourcesJson { get; set; }

    /// <summary>Хеш исходных данных, параметров и версии формул.</summary>
    public required string InputHash { get; set; }

    /// <summary>Версия формул модуля расчётов.</summary>
    public required string FormulaVersion { get; set; }

    /// <summary>Результат расчёта с объяснением каждой метрики (JSON).</summary>
    public required string ResultJson { get; set; }

    /// <summary>Объяснение ИИ (JSON). Появится вместе с ИИ-сервисом.</summary>
    public string? AiExplanationJson { get; set; }

    public AnalysisStatus Status { get; private set; } = AnalysisStatus.Draft;

    /// <summary>Кто запустил расчёт.</summary>
    public Guid CreatedByUserId { get; set; }

    /// <summary>Комментарий проверяющего при запросе исправлений.</summary>
    public string? ReviewComment { get; private set; }

    /// <summary>Отправить черновик на проверку.</summary>
    public void SubmitForReview()
    {
        Ensure(AnalysisStatus.Draft, "отправить на проверку");
        Status = AnalysisStatus.InReview;
    }

    /// <summary>Вернуть на исправление.</summary>
    public void RequestChanges(string comment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(comment);
        Ensure(AnalysisStatus.InReview, "запросить исправления");
        Status = AnalysisStatus.NeedsFix;
        ReviewComment = comment;
    }

    /// <summary>Подтвердить. Чек-лист должен быть отмечен полностью.</summary>
    public void Approve(ReviewChecklist checklist)
    {
        ArgumentNullException.ThrowIfNull(checklist);
        Ensure(AnalysisStatus.InReview, "подтвердить");
        if (!checklist.IsComplete)
        {
            throw new InvalidOperationException("Перед подтверждением нужно отметить все пункты чек-листа");
        }

        Status = AnalysisStatus.Approved;
    }

    private void Ensure(AnalysisStatus expected, string action)
    {
        if (Status != expected)
        {
            throw new AnalysisStatusException(Status, action);
        }
    }
}

/// <summary>Чек-лист специалиста (5.1): все пять пунктов обязательны.</summary>
public sealed record ReviewChecklist(
    bool PeriodCorrect,
    bool TotalsMatchSource,
    bool NoDuplicatesOrGaps,
    bool AssumptionsRecorded,
    bool ConclusionsFollowFromNumbers)
{
    public bool IsComplete =>
        PeriodCorrect && TotalsMatchSource && NoDuplicatesOrGaps && AssumptionsRecorded && ConclusionsFollowFromNumbers;
}

/// <summary>Почему скачивание закрыто.</summary>
public enum ExportDenial
{
    /// <summary>Скачивание разрешено.</summary>
    None,

    /// <summary>Результат не подтверждён (403 not_approved).</summary>
    NotApproved,

    /// <summary>Подтверждён, но данные изменились: input_hash не совпадает (403 approval_stale).</summary>
    Stale,
}

/// <summary>Серверный запрет скачивания (5.1, правило 3).</summary>
public static class ExportGate
{
    /// <param name="result">Версия результата.</param>
    /// <param name="currentInputHash">Хеш текущих данных, null — версия уже не последняя.</param>
    public static ExportDenial Check(AnalysisResult result, string? currentInputHash)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Status != AnalysisStatus.Approved)
        {
            return ExportDenial.NotApproved;
        }

        return currentInputHash is not null && string.Equals(result.InputHash, currentInputHash, StringComparison.Ordinal)
            ? ExportDenial.None
            : ExportDenial.Stale;
    }
}
