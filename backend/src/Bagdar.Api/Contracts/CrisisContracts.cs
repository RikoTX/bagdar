using Bagdar.Domain.Agent;
using Bagdar.Domain.Crisis;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Строка журнала репутации (FR-1309): дата, что случилось, уровень, чья вина, ответственный, статус.</summary>
public sealed record IncidentListItemResponse(
    Guid Id,
    string Title,
    IncidentStatus Status,
    IncidentLevel? Level,
    IncidentLevel? SuggestedLevel,
    FaultType? FaultType,
    Guid? ResponsibleUserId,
    string? ResponsibleName,
    bool ProposedByAgent,
    bool DataBreach,
    int StepsDone,
    DateTimeOffset? NextDueAt,
    int? NextDueStep,
    DateTimeOffset CreatedAt,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt);

/// <summary>Шаг инцидента (FR-1303): что делать, срок с таймером, ответственный, статус, роль агента.</summary>
public sealed record IncidentStepResponse(
    int Number,
    string Title,
    string DueText,
    string AgentRole,
    DateTimeOffset? DueAt,
    Guid? ResponsibleUserId,
    string? ResponsibleName,
    IncidentStepStatus Status,
    string? Notes,
    DateTimeOffset? CompletedAt,
    string? CompletedByName);

/// <summary>Черновик или утверждённое кризисное заявление (action_request crisis_statement).</summary>
public sealed record StatementResponse(
    Guid Id,
    StatementTemplate Template,
    ActionStatus Status,
    string DraftText,
    string? FinalText,
    IReadOnlyList<string> UnfilledFields,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    DateTimeOffset CreatedAt);

/// <summary>Справочник из ТЗ для экрана: 10 шагов, уровни, стратегии по типу вины, шаблоны заявлений.</summary>
public sealed record CrisisGuideResponse(
    IReadOnlyList<StepDefinition> Steps,
    IReadOnlyList<LevelDefinition> Levels,
    IReadOnlyList<FaultStrategy> Strategies,
    IReadOnlyList<TemplateDefinition> Templates);

/// <summary>Карточка инцидента: уровень, тип вины, факты, поля заявлений, утечка данных, шаги и заявления.</summary>
public sealed record IncidentResponse(
    Guid Id,
    string Title,
    IncidentStatus Status,
    IncidentLevel? SuggestedLevel,
    string? SuggestedLevelReason,
    IncidentLevel? Level,
    string? LevelApprovedByName,
    DateTimeOffset? LevelApprovedAt,
    FaultType? FaultType,
    string? What,
    string? WhenText,
    string? Where,
    string? WhoAffected,
    string? Evidence,
    string? ActionsTaken,
    string? Remedy,
    string? Measures,
    string? Contact,
    DateTimeOffset? NextUpdateAt,
    Guid? ResponsibleUserId,
    string? ResponsibleName,
    bool DataBreach,
    DateTimeOffset? AuthorityNotifyDueAt,
    DateTimeOffset? AuthorityNotifiedAt,
    Guid? ConversationId,
    bool ProposedByAgent,
    DateTimeOffset CreatedAt,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<IncidentStepResponse> Steps,
    IReadOnlyList<StatementResponse> Statements);

/// <summary>Открыть инцидент вручную (FR-1301). Level — уровень, который сразу утверждает создатель (только владелец).</summary>
public sealed record CreateIncidentRequest(string Title, string? What, IncidentLevel? Level);

public sealed class CreateIncidentRequestValidator : AbstractValidator<CreateIncidentRequest>
{
    public CreateIncidentRequestValidator()
    {
        RuleFor(r => r.Title).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.What).MaximumLength(2000).WithName("Что произошло");
        RuleFor(r => r.Level).IsInEnum().WithName("Уровень");
    }
}

/// <summary>
/// Изменить карточку инцидента. Поля карточки передаются целиком (как в форме). Status и Level — null, если не меняются:
/// Status — открыть предложенный агентом, отклонить, закрыть или вернуть в работу; Level — утвердить уровень (FR-1302).
/// </summary>
public sealed record UpdateIncidentRequest(
    string Title,
    FaultType? FaultType,
    string? What,
    string? WhenText,
    string? Where,
    string? WhoAffected,
    string? Evidence,
    string? ActionsTaken,
    string? Remedy,
    string? Measures,
    string? Contact,
    DateTimeOffset? NextUpdateAt,
    Guid? ResponsibleUserId,
    bool DataBreach,
    bool AuthorityNotified,
    IncidentStatus? Status,
    IncidentLevel? Level);

public sealed class UpdateIncidentRequestValidator : AbstractValidator<UpdateIncidentRequest>
{
    public UpdateIncidentRequestValidator()
    {
        RuleFor(r => r.Title).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.FaultType).IsInEnum().WithName("Тип вины");
        RuleFor(r => r.What).MaximumLength(2000).WithName("Что произошло");
        RuleFor(r => r.WhenText).MaximumLength(500).WithName("Когда");
        RuleFor(r => r.Where).MaximumLength(500).WithName("Где");
        RuleFor(r => r.WhoAffected).MaximumLength(1000).WithName("Кто пострадал");
        RuleFor(r => r.Evidence).MaximumLength(2000).WithName("Доказательства");
        RuleFor(r => r.ActionsTaken).MaximumLength(2000).WithName("Что сделано");
        RuleFor(r => r.Remedy).MaximumLength(2000).WithName("Решение для пострадавших");
        RuleFor(r => r.Measures).MaximumLength(2000).WithName("Меры");
        RuleFor(r => r.Contact).MaximumLength(500).WithName("Контакт");
        RuleFor(r => r.Status).IsInEnum().NotEqual(IncidentStatus.Proposed).WithName("Статус")
            .WithMessage("Вернуть инцидент в «предложен» нельзя");
        RuleFor(r => r.Level).IsInEnum().WithName("Уровень");
    }
}

/// <summary>Изменить шаг (FR-1303): статус, ответственный, заметки.</summary>
public sealed record UpdateIncidentStepRequest(IncidentStepStatus Status, Guid? ResponsibleUserId, string? Notes);

public sealed class UpdateIncidentStepRequestValidator : AbstractValidator<UpdateIncidentStepRequest>
{
    public UpdateIncidentStepRequestValidator()
    {
        RuleFor(r => r.Status).IsInEnum().WithName("Статус");
        RuleFor(r => r.Notes).MaximumLength(4000).WithName("Заметки");
    }
}

/// <summary>Подготовить черновик заявления по шаблону (FR-1305): поля заполняются фактами из карточки.</summary>
public sealed record DraftStatementRequest(StatementTemplate Template);

public sealed class DraftStatementRequestValidator : AbstractValidator<DraftStatementRequest>
{
    public DraftStatementRequestValidator()
    {
        RuleFor(r => r.Template).IsInEnum().WithName("Шаблон");
    }
}

/// <summary>
/// Помощь агента по инциденту (FR-1302, FR-1303): предложение уровня и типа вины, подсказки к шагам,
/// список пострадавших с личными текстами (шаг 6) и счётчики репутации за 30 дней (шаг 9).
/// </summary>
public sealed record IncidentAssistResponse(
    IncidentSuggestion Suggestion,
    IReadOnlyList<StepAssist> Steps,
    IReadOnlyList<AffectedCustomerResponse> Affected,
    ReputationResponse? Reputation,
    PlaybookItemsResponse? Playbook);

/// <summary>Клиент, которого коснулся инцидент: диалог с жалобой и личный текст для него.</summary>
public sealed record AffectedCustomerResponse(Guid ConversationId, string CustomerName, string? Complaint, DateTimeOffset At, string Text);

/// <summary>Репутация (шаг 9): 30 дней от открытия инцидента и столько же дней до него для сравнения.</summary>
public sealed record ReputationResponse(
    DateTimeOffset From,
    DateTimeOffset To,
    ReputationCounters During,
    ReputationCounters Before,
    int RepeatIncidents);
