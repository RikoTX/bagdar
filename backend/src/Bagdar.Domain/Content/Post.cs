using Bagdar.Domain.Common;

namespace Bagdar.Domain.Content;

/// <summary>Формат публикации (FR-1102).</summary>
public enum PostFormat
{
    Reels,
    Post,
    Stories,
    Carousel,
}

/// <summary>Цель публикации (FR-1102).</summary>
public enum PostGoal
{
    Reach,
    Leads,
    Sales,
}

/// <summary>Статус карточки: идея → на проверке → утверждено → опубликовано (FR-1102).</summary>
public enum PostStatus
{
    Idea,
    InReview,
    Approved,
    Published,
}

/// <summary>
/// Карточка публикации контент-плана (6.11, 9.3). Кодовое слово связывает заявку и продажу с публикацией
/// и уникально в бизнесе. Черновик ИИ и итоговый текст человека хранятся отдельно.
/// </summary>
public sealed class Post : BusinessEntity
{
    public DateOnly PublishOn { get; set; }

    public PostFormat Format { get; set; }

    /// <summary>Кому адресована публикация.</summary>
    public string? Segment { get; set; }

    /// <summary>Что предлагаем.</summary>
    public string? Offer { get; set; }

    public PostGoal Goal { get; set; }

    /// <summary>Кодовое слово в верхнем регистре; уникально в бизнесе.</summary>
    public required string CodeWord { get; set; }

    /// <summary>Тема публикации.</summary>
    public required string Topic { get; set; }

    /// <summary>Товар, который продаёт публикация: прибыль с продажи для таблицы CPA. Null — по средней марже.</summary>
    public Guid? ProductId { get; set; }

    /// <summary>Повтор какой публикации: цепочка повторов — циклы для правил R-STOP и R-SCALE.</summary>
    public Guid? RepeatOfPostId { get; set; }

    /// <summary>Текст и сценарий от ИИ, как он его написал.</summary>
    public string? AiDraft { get; set; }

    /// <summary>Итоговый текст после правок человека.</summary>
    public string? FinalText { get; set; }

    public PostStatus Status { get; set; }

    /// <summary>Ссылка на опубликованный пост (FR-1104).</summary>
    public string? Link { get; set; }

    /// <summary>Карточку предложил ИИ (контент-план), а не человек.</summary>
    public bool IsAiGenerated { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

/// <summary>Откуда метрики публикации.</summary>
public enum MetricSource
{
    Api,
    Manual,
}

/// <summary>Снимок метрик публикации (9.3, FR-1202): внимание и интерес. Ввод вручную или из Instagram API.</summary>
public sealed class PostMetric : BusinessEntity
{
    public Guid PostId { get; set; }

    public DateOnly SnapshotOn { get; set; }

    public long? Views { get; set; }

    public long? Reach { get; set; }

    /// <summary>Доля пропуска в первые 3 секунды, проценты 0–100.</summary>
    public decimal? SkipRate3s { get; set; }

    /// <summary>Среднее время просмотра, секунды.</summary>
    public decimal? AverageWatchSeconds { get; set; }

    public long? Likes { get; set; }

    public long? Comments { get; set; }

    public long? Saves { get; set; }

    public long? Shares { get; set; }

    public MetricSource Source { get; set; }

    public Guid? EnteredByUserId { get; set; }
}

/// <summary>Тип расхода (9.3).</summary>
public enum ExpenseKind
{
    Shooting,
    Ads,
    Blogger,
    Messages,
    Ai,
    Video,
}

/// <summary>Расход на публикацию или кампанию (9.3). Деньги — в целых тенге.</summary>
public sealed class Expense : BusinessEntity
{
    public ExpenseKind Kind { get; set; }

    public long Amount { get; set; }

    public DateOnly SpentOn { get; set; }

    /// <summary>Публикация, на которую потрачено. Null — расход кампании.</summary>
    public Guid? PostId { get; set; }

    /// <summary>Название кампании, если расход не относится к одной публикации.</summary>
    public string? Campaign { get; set; }

    public string? Note { get; set; }

    public Guid EnteredByUserId { get; set; }
}

/// <summary>Вид недельного отчёта (FR-1201): предварительный на 7-й день, итоговый на 9-й.</summary>
public enum WeeklyReportKind
{
    Preliminary,
    Final,
}

/// <summary>Собранный недельный отчёт (FR-1201, FR-1202): снимок блоков на момент сборки.</summary>
public sealed class WeeklyReport : BusinessEntity
{
    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public WeeklyReportKind Kind { get; set; }

    /// <summary>Блоки отчёта (JSON): внимание, интерес, лиды, продажи, деньги, офферы, вывод.</summary>
    public required string DataJson { get; set; }

    public Guid CreatedByUserId { get; set; }
}

/// <summary>Решение маркетолога по публикации (9.3 decisions).</summary>
public enum PostDecisionKind
{
    Repeat,
    Scale,
    Fix,
    Stop,
    Observe,
}

/// <summary>
/// Рекомендация системы по правилу 8.3 и решение человека (9.3 decisions): код правила, решение,
/// дата проверки результата и итог.
/// </summary>
public sealed class Decision : BusinessEntity
{
    public Guid PostId { get; set; }

    /// <summary>Код правила, по которому система предложила решение; null — правило не сработало.</summary>
    public string? RuleCode { get; set; }

    /// <summary>Что предложила система, словами.</summary>
    public required string Recommendation { get; set; }

    public PostDecisionKind HumanDecision { get; set; }

    public string? Comment { get; set; }

    public Guid DecidedByUserId { get; set; }

    /// <summary>Когда проверить результат решения.</summary>
    public DateOnly? CheckOn { get; set; }

    /// <summary>Итог после проверки.</summary>
    public string? Outcome { get; set; }
}
