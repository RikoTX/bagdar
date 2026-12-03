using Bagdar.Domain.Common;
using Bagdar.Domain.Crisis;

namespace Bagdar.Domain.Agent;

/// <summary>Тип исходящего действия (9.4). Пока — сообщение клиенту и кризисное заявление; публикации, рассылки, расходы — позже.</summary>
public enum ActionType
{
    SendMessage,

    /// <summary>Кризисное заявление (6.13): утверждает только владелец, на всех этапах (таблица 5.2).</summary>
    CrisisStatement,
}

/// <summary>Статус действия (5.2): proposed → approved или rejected → executed или failed.</summary>
public enum ActionStatus
{
    Proposed,
    Approved,
    Rejected,
    Executed,
    Failed,
}

/// <summary>
/// Действие на подтверждение (5.2, HR-5.2.1). Агент не отправляет сам: он предлагает, человек утверждает
/// (можно с правкой текста) или отклоняет. Пара «черновик ИИ → итоговый текст» сохраняется для следующих черновиков (7.6).
/// </summary>
public sealed class ActionRequest : BusinessEntity
{
    public ActionType Type { get; set; }

    public ActionStatus Status { get; set; }

    public Guid? ConversationId { get; set; }

    /// <summary>Инцидент кризисного заявления.</summary>
    public Guid? IncidentId { get; set; }

    /// <summary>Шаблон кризисного заявления (FR-1305).</summary>
    public StatementTemplate? Template { get; set; }

    /// <summary>Что предложил агент.</summary>
    public required string DraftText { get; set; }

    /// <summary>Что ушло на самом деле: черновик или его правка человеком.</summary>
    public string? FinalText { get; set; }

    /// <summary>Почему нужно подтверждение: этап самостоятельности, пауза агента, тема.</summary>
    public string? Reason { get; set; }

    public Guid? DecidedByUserId { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public DateTimeOffset? ExecutedAt { get; set; }

    public string? Error { get; set; }
}

/// <summary>Вызов модели ИИ (9.4, AI-7.1.8): модель, токены, задержка, прошёл ли ответ проверку.</summary>
public sealed class AiCall : BusinessEntity
{
    /// <summary>Для чего вызывали: customer_reply, assistant, analysis_explain.</summary>
    public required string Context { get; set; }

    public Guid? ConversationId { get; set; }

    public required string Model { get; set; }

    public int Attempt { get; set; }

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public int LatencyMs { get; set; }

    public bool Passed { get; set; }

    /// <summary>Ошибки проверки или сбой провайдера.</summary>
    public string? Errors { get; set; }
}
