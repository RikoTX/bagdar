using Bagdar.Domain.Common;

namespace Bagdar.Domain.Crisis;

/// <summary>Уровень ситуации (FR-1302, таблица FR-1304). Предлагает агент, утверждает человек.</summary>
public enum IncidentLevel
{
    Green,
    Yellow,
    Red,

    /// <summary>Наблюдение: спам или провокация без претензии — зафиксировать, публично не отвечать.</summary>
    Watch,
}

/// <summary>Тип вины по SCCT (FR-1304): от него зависит стратегия ответа.</summary>
public enum FaultType
{
    /// <summary>Ложный слух.</summary>
    Rumor,

    /// <summary>Бизнес сам пострадал.</summary>
    Victim,

    /// <summary>Случайный сбой, впервые.</summary>
    AccidentFirst,

    /// <summary>Сбой повторяется или плохая репутация.</summary>
    AccidentRepeat,

    /// <summary>Ошибка сотрудника или нарушение.</summary>
    OurFault,

    /// <summary>Вина не установлена.</summary>
    Unknown,
}

/// <summary>
/// Статус инцидента. Proposed — агент предложил по жалобе в диалоге, человек открывает или отклоняет (FR-1301).
/// </summary>
public enum IncidentStatus
{
    Proposed,
    Open,
    Closed,
    Dismissed,
}

public enum IncidentStepStatus
{
    Pending,
    InProgress,
    Done,
}

/// <summary>Шаблон кризисного заявления (FR-1305).</summary>
public enum StatementTemplate
{
    /// <summary>«Идёт проверка».</summary>
    UnderReview,

    /// <summary>«Наша вина подтверждена».</summary>
    FaultConfirmed,

    /// <summary>«Слух не подтвердился».</summary>
    Refuted,
}

/// <summary>
/// Кризисная ситуация (9.4, 6.13): уровень, тип вины, факты, ответственный, утечка данных со сроком уведомления.
/// Поля карточки — единственный источник для полей заявления (FR-1306): агент факты не придумывает.
/// </summary>
public sealed class Incident : BusinessEntity
{
    /// <summary>Короткое название для журнала репутации.</summary>
    public required string Title { get; set; }

    public IncidentStatus Status { get; set; }

    /// <summary>Уровень, который предложил агент, и почему.</summary>
    public IncidentLevel? SuggestedLevel { get; set; }

    public string? SuggestedLevelReason { get; set; }

    /// <summary>Уровень, утверждённый человеком.</summary>
    public IncidentLevel? Level { get; set; }

    public Guid? LevelApprovedByUserId { get; set; }

    public DateTimeOffset? LevelApprovedAt { get; set; }

    public FaultType? FaultType { get; set; }

    /// <summary>Факты (шаг 3): что, когда, где, кто пострадал, доказательства.</summary>
    public string? What { get; set; }

    public string? WhenText { get; set; }

    public string? Where { get; set; }

    public string? WhoAffected { get; set; }

    public string? Evidence { get; set; }

    /// <summary>Что уже сделано — поле [действия] заявления.</summary>
    public string? ActionsTaken { get; set; }

    /// <summary>Решение для пострадавших — поле [решение для пострадавших]. Компенсацию обещает только человек (FR-1307).</summary>
    public string? Remedy { get; set; }

    /// <summary>Меры, чтобы не повторилось, — поле [меры].</summary>
    public string? Measures { get; set; }

    /// <summary>Контакт для пострадавших — поле [контакт].</summary>
    public string? Contact { get; set; }

    /// <summary>Когда будет следующее обновление — поле [дата и время обновления].</summary>
    public DateTimeOffset? NextUpdateAt { get; set; }

    public Guid? ResponsibleUserId { get; set; }

    /// <summary>Утечка персональных данных (FR-1308): уполномоченный орган уведомляется в течение рабочего дня.</summary>
    public bool DataBreach { get; set; }

    public DateTimeOffset? AuthorityNotifyDueAt { get; set; }

    public DateTimeOffset? AuthorityNotifiedAt { get; set; }

    /// <summary>Диалог с жалобой, по которому агент предложил инцидент.</summary>
    public Guid? ConversationId { get; set; }

    public bool ProposedByAgent { get; set; }

    public Guid? CreatedByUserId { get; set; }

    /// <summary>Когда инцидент открыт человеком: от этого времени считаются сроки шагов.</summary>
    public DateTimeOffset? OpenedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }
}

/// <summary>Шаг ведения инцидента (FR-1303): срок, ответственный, статус, заметки.</summary>
public sealed class IncidentStep : BusinessEntity
{
    public Guid IncidentId { get; set; }

    /// <summary>Номер шага 1–10.</summary>
    public int Number { get; set; }

    /// <summary>Срок. Null — шаг без фиксированного срока: «после фактов», «после исправления», «в конце».</summary>
    public DateTimeOffset? DueAt { get; set; }

    public Guid? ResponsibleUserId { get; set; }

    public IncidentStepStatus Status { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public Guid? CompletedByUserId { get; set; }
}
