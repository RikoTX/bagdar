using Bagdar.Api.Content;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Content;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Создание или правка карточки публикации (FR-1102). Кодовое слово хранится в верхнем регистре.</summary>
public sealed record PostRequest(
    DateOnly PublishOn,
    PostFormat Format,
    string? Segment,
    string? Offer,
    PostGoal Goal,
    string CodeWord,
    string Topic,
    Guid? ProductId,
    Guid? RepeatOfPostId,
    string? FinalText);

/// <summary>Карточка публикации с результатами по кодовому слову.</summary>
public sealed record PostResponse(
    Guid Id,
    DateOnly PublishOn,
    PostFormat Format,
    string? Segment,
    string? Offer,
    PostGoal Goal,
    string CodeWord,
    string Topic,
    Guid? ProductId,
    string? ProductName,
    Guid? RepeatOfPostId,
    string? AiDraft,
    string? FinalText,
    PostStatus Status,
    string? Link,
    bool IsAiGenerated,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? PublishedAt,
    long Spend,
    int Leads,
    int Sales,
    PostMetricResponse? LatestMetrics,
    DateTimeOffset UpdatedAt);

/// <summary>Ссылка на опубликованный пост (FR-1104).</summary>
public sealed record PublishedRequest(string Link);

/// <summary>Снимок метрик, ввод вручную (FR-1202). Пустое поле — показатель не известен.</summary>
public sealed record PostMetricRequest(
    DateOnly SnapshotOn,
    long? Views,
    long? Reach,
    decimal? SkipRate3s,
    decimal? AverageWatchSeconds,
    long? Likes,
    long? Comments,
    long? Saves,
    long? Shares);

public sealed record PostMetricResponse(
    Guid Id,
    DateOnly SnapshotOn,
    long? Views,
    long? Reach,
    decimal? SkipRate3s,
    decimal? AverageWatchSeconds,
    long? Likes,
    long? Comments,
    long? Saves,
    long? Shares,
    MetricSource Source);

/// <summary>Расход: на публикацию (PostId) или на кампанию (Campaign).</summary>
public sealed record ExpenseRequest(ExpenseKind Kind, long Amount, DateOnly SpentOn, Guid? PostId, string? Campaign, string? Note);

public sealed record ExpenseResponse(
    Guid Id,
    ExpenseKind Kind,
    long Amount,
    DateOnly SpentOn,
    Guid? PostId,
    string? PostCodeWord,
    string? PostTopic,
    string? Campaign,
    string? Note,
    string? EnteredBy,
    DateTimeOffset CreatedAt);

/// <summary>Публикация, к которой можно привязать расход.</summary>
public sealed record ExpensePostOption(Guid Id, string CodeWord, string Topic, DateOnly PublishOn);

/// <summary>Контент-план на неделю от ИИ (FR-1101): с какой даты и сколько публикаций.</summary>
public sealed record GeneratePlanRequest(DateOnly WeekStart, int Count);

/// <summary>Итог генерации: созданные идеи и причина, если ИИ не справился.</summary>
public sealed record GeneratePlanResponse(IReadOnlyList<PostResponse> Posts, string? Failure);

/// <summary>Черновик текста от ИИ для одной карточки (FR-1103).</summary>
public sealed record PostAiResponse(PostResponse Post, string? Failure);

/// <summary>Таблица CPA, посчитанная сейчас (FR-1203–FR-1205), и последнее решение маркетолога по публикациям.</summary>
public sealed record CpaReportResponse(CpaTable Table, IReadOnlyList<DecisionResponse> Decisions);

/// <summary>Решение маркетолога по публикации (9.3 decisions).</summary>
public sealed record DecisionRequest(Guid PostId, PostDecisionKind Decision, string? Comment, DateOnly? CheckOn);

public sealed record DecisionResponse(
    Guid Id,
    Guid PostId,
    string? RuleCode,
    string Recommendation,
    PostDecisionKind Decision,
    string? Comment,
    string? DecidedByName,
    DateOnly? CheckOn,
    DateTimeOffset CreatedAt);

/// <summary>Собрать недельный отчёт за 7 дней с PeriodStart (FR-1201). Null — последние 7 дней.</summary>
public sealed record WeeklyReportRequest(DateOnly? PeriodStart);

public sealed record WeeklyReportResponse(
    Guid Id,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    WeeklyReportKind Kind,
    WeeklyReportData Data,
    DateTimeOffset CreatedAt);

/// <summary>Блоки отчёта (FR-1202). Числа — суммы по публикациям периода; null — нет данных.</summary>
public sealed record WeeklyReportData(
    int Posts,
    WeeklyAttention Attention,
    WeeklyInterest Interest,
    int Leads,
    int Sales,
    long Revenue,
    CpaTable Money,
    IReadOnlyList<WeeklyOffer> Offers);

public sealed record WeeklyAttention(long? Views, long? Reach, decimal? SkipRate3s, decimal? AverageWatchSeconds);

public sealed record WeeklyInterest(long? Likes, long? Comments, long? Saves, long? Shares);

/// <summary>Заявки и продажи по офферу и сегменту.</summary>
public sealed record WeeklyOffer(string Offer, string Segment, int Posts, int Leads, int Sales, long Revenue);

public sealed class PostRequestValidator : AbstractValidator<PostRequest>
{
    public PostRequestValidator()
    {
        RuleFor(r => r.Format).IsInEnum().WithName("Формат");
        RuleFor(r => r.Goal).IsInEnum().WithName("Цель");
        RuleFor(r => r.Topic).NotEmpty().MaximumLength(300).WithName("Тема");
        RuleFor(r => r.Segment).MaximumLength(300).WithName("Сегмент");
        RuleFor(r => r.Offer).MaximumLength(300).WithName("Оффер");
        RuleFor(r => r.FinalText).MaximumLength(4000).WithName("Текст");
        RuleFor(r => r.CodeWord)
            .NotEmpty().WithName("Кодовое слово")
            .Must(c => CodeWords.IsValid(c))
            .WithMessage("Кодовое слово — одно слово из 3–40 букв или цифр, без пробелов");
    }
}

public sealed class PublishedRequestValidator : AbstractValidator<PublishedRequest>
{
    public PublishedRequestValidator()
    {
        RuleFor(r => r.Link)
            .NotEmpty().MaximumLength(500).WithName("Ссылка")
            .Must(l => Uri.TryCreate(l, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            .WithMessage("Вставьте ссылку на публикацию, начиная с https://");
    }
}

public sealed class PostMetricRequestValidator : AbstractValidator<PostMetricRequest>
{
    public PostMetricRequestValidator(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        RuleFor(r => r.SnapshotOn)
            .Must(d => d <= DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime.AddDays(1)))
            .WithMessage("Дата снимка не может быть в будущем");
        RuleFor(r => r.Views).GreaterThanOrEqualTo(0).WithName("Просмотры");
        RuleFor(r => r.Reach).GreaterThanOrEqualTo(0).WithName("Охват");
        RuleFor(r => r.SkipRate3s).InclusiveBetween(0, 100).WithName("Доля пропуска");
        RuleFor(r => r.AverageWatchSeconds).GreaterThanOrEqualTo(0).WithName("Среднее время");
        RuleFor(r => r.Likes).GreaterThanOrEqualTo(0).WithName("Лайки");
        RuleFor(r => r.Comments).GreaterThanOrEqualTo(0).WithName("Комментарии");
        RuleFor(r => r.Saves).GreaterThanOrEqualTo(0).WithName("Сохранения");
        RuleFor(r => r.Shares).GreaterThanOrEqualTo(0).WithName("Репосты");
        RuleFor(r => r)
            .Must(r => r.Views is not null || r.Reach is not null || r.Likes is not null || r.Comments is not null
                || r.Saves is not null || r.Shares is not null || r.SkipRate3s is not null || r.AverageWatchSeconds is not null)
            .WithName("Метрики")
            .WithMessage("Заполните хотя бы один показатель");
    }
}

public sealed class ExpenseRequestValidator : AbstractValidator<ExpenseRequest>
{
    public ExpenseRequestValidator()
    {
        RuleFor(r => r.Kind).IsInEnum().WithName("Тип расхода");
        RuleFor(r => r.Amount).GreaterThan(0).WithName("Сумма");
        RuleFor(r => r.Campaign).MaximumLength(200).WithName("Кампания");
        RuleFor(r => r.Note).MaximumLength(500).WithName("Комментарий");
        RuleFor(r => r)
            .Must(r => r.PostId is not null || !string.IsNullOrWhiteSpace(r.Campaign))
            .WithName("Публикация")
            .WithMessage("Выберите публикацию или укажите кампанию");
    }
}

public sealed class GeneratePlanRequestValidator : AbstractValidator<GeneratePlanRequest>
{
    public GeneratePlanRequestValidator()
    {
        RuleFor(r => r.Count).InclusiveBetween(1, 10).WithName("Количество публикаций");
    }
}

public sealed class DecisionRequestValidator : AbstractValidator<DecisionRequest>
{
    public DecisionRequestValidator()
    {
        RuleFor(r => r.Decision).IsInEnum().WithName("Решение");
        RuleFor(r => r.Comment).MaximumLength(1000).WithName("Комментарий");
    }
}
