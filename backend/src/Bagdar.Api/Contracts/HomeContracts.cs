using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Leads;

namespace Bagdar.Api.Contracts;

/// <summary>
/// Главная (SCR-02): что требует внимания сегодня. Продавцу — только его диалоги и лиды,
/// без очереди анализов и расходов (их поля — null).
/// </summary>
public sealed record HomeResponse(
    IReadOnlyList<HomeConversation> Attention,
    int AttentionTotal,
    IReadOnlyList<HomeLead> HotLeads,
    int HotLeadsTotal,
    int DraftsWaiting,
    int? AnalysesInReview,
    IReadOnlyList<HomeIncident> Incidents,
    HomeSpend? Spend,
    string? LimitWarning);

/// <summary>Диалог, который ждёт человека: агент передал его (NeedsHuman) или клиенту не ответили.</summary>
public sealed record HomeConversation(
    Guid Id,
    string CustomerName,
    Channel Channel,
    bool NeedsHuman,
    string? HandoffReason,
    string? LastMessage,
    DateTimeOffset WaitingSince);

public sealed record HomeLead(
    Guid Id,
    Guid ConversationId,
    string CustomerName,
    string? Need,
    LeadStage Stage,
    long Amount,
    string? NextStep,
    DateTimeOffset UpdatedAt);

public sealed record HomeIncident(Guid Id, string Title, IncidentStatus Status, IncidentLevel? Level, IncidentLevel? SuggestedLevel, DateTimeOffset CreatedAt);

/// <summary>Расход с начала месяца по часовому поясу бизнеса.</summary>
public sealed record HomeSpend(DateOnly From, long Expenses, int AiRequests, int MessagesSent);
