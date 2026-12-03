using Bagdar.Domain.Common;

namespace Bagdar.Domain.Market;

/// <summary>Критерий сравнения с конкурентами (FR-702).</summary>
public enum CompetitorCriterion
{
    /// <summary>Подписчики, число.</summary>
    Followers,

    /// <summary>Публикаций в неделю, число.</summary>
    PostsPerWeek,

    /// <summary>Вовлечённость (ER), проценты.</summary>
    EngagementRate,

    /// <summary>Цены: текст, например «платье 17 000 ₸».</summary>
    Prices,

    Offers,

    Delivery,

    Payment,

    /// <summary>Время ответа клиенту, минуты.</summary>
    ResponseMinutes,

    /// <summary>Частые жалобы.</summary>
    Complaints,

    /// <summary>Темы и форматы контента.</summary>
    Content,
}

/// <summary>Откуда взято значение (FR-704). Парсинга нет (FR-706): только официальные API и ручной ввод.</summary>
public enum DataSource
{
    Api,
    PublicPage,
    TwoGis,
    MysteryShopper,
    Manual,
}

/// <summary>
/// Строка сравнения (9.3, competitors): конкурент или сам бизнес (<see cref="IsSelf"/>, одна строка на бизнес).
/// Значения критериев — в <see cref="CompetitorValue"/>, у каждого источник и дата проверки.
/// </summary>
public sealed class Competitor : BusinessEntity
{
    public required string Name { get; set; }

    /// <summary>Аккаунт или ссылка: @shop, 2ГИС, сайт.</summary>
    public string? Account { get; set; }

    /// <summary>Это наш бизнес, а не конкурент.</summary>
    public bool IsSelf { get; set; }

    public List<CompetitorValue> Values { get; set; } = [];
}

/// <summary>Значение одного критерия у конкурента: число или текст, источник и дата проверки (FR-704).</summary>
public sealed class CompetitorValue : BusinessEntity
{
    public Guid CompetitorId { get; set; }

    public CompetitorCriterion Criterion { get; set; }

    /// <summary>Число для подписчиков, публикаций, ER и времени ответа.</summary>
    public decimal? Number { get; set; }

    /// <summary>Текст для цен, офферов, доставки, оплаты, жалоб и контента.</summary>
    public string? Text { get; set; }

    public DataSource Source { get; set; }

    public DateOnly CheckedOn { get; set; }
}

/// <summary>Статус предложения о коллаборации (FR-804). Отправляет всегда человек.</summary>
public enum PartnerProposalStatus
{
    None,
    Drafted,
    Sent,
    Accepted,
    Declined,
}

/// <summary>
/// Кандидат в партнёры (9.3, partners): баллы по пяти критериям 0–2 (FR-801). Решение считает код (FR-802).
/// «Общую аудиторию» ставит специалист; ИИ только предлагает оценку (FR-803).
/// </summary>
public sealed class Partner : BusinessEntity
{
    public required string Name { get; set; }

    public string? Account { get; set; }

    /// <summary>Чем занимается: салон красоты, обувной магазин.</summary>
    public string? Niche { get; set; }

    public string? City { get; set; }

    /// <summary>Общая аудитория, оценка специалиста. Null — ещё не оценена, решения нет.</summary>
    public int? SharedAudience { get; set; }

    /// <summary>Оценка общей аудитории, которую предложил ИИ. Только подсказка.</summary>
    public int? SharedAudienceSuggested { get; set; }

    public string? SharedAudienceReason { get; set; }

    public int NotCompetitor { get; set; }

    public int SameCity { get; set; }

    public int Engagement { get; set; }

    public int Reputation { get; set; }

    public string? Notes { get; set; }

    public PartnerProposalStatus ProposalStatus { get; set; }

    /// <summary>Черновик предложения от ИИ. Хранится отдельно от текста человека.</summary>
    public string? ProposalDraft { get; set; }

    /// <summary>Текст, который человек утвердил или поправил.</summary>
    public string? ProposalText { get; set; }
}
