using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;

namespace Bagdar.Api.Contracts;

/// <summary>Поле в квадратных скобках. Value = null — значения нет в базе, продавец дописывает его сам (FR-406).</summary>
public sealed record HintFieldResponse(string Name, string? Value);

/// <summary>Вариант фразы: Template — с полями в скобках, Text — с подставленными значениями из базы.</summary>
public sealed record HintPhraseResponse(string Template, string Text, IReadOnlyList<HintFieldResponse> Fields);

/// <summary>Подсказка продавцу (FR-404): ситуация, совет и варианты фразы.</summary>
public sealed record SituationHintResponse(SalesSituation Situation, string Title, string Advice, IReadOnlyList<HintPhraseResponse> Phrases);

/// <summary>
/// Сводка для продавца (FR-402): кто клиент, что хочет, что уже ответил агент, статус лида и следующий шаг.
/// Handoff* заполнены, если агент передал диалог человеку.
/// </summary>
public sealed record HandoffSummaryResponse(
    CustomerResponse Customer,
    Channel Channel,
    string? Need,
    LeadTemperature? LeadTemperature,
    string? LeadTemperatureReason,
    LeadStage? LeadStage,
    IReadOnlyList<string> AgentAnswers,
    bool HandedOff,
    HandoffKind? HandoffKind,
    string? HandoffReason,
    DateTimeOffset? HandedOffAt,
    string? NextStep);

/// <summary>
/// Ответ GET /conversations/{id}/hints: сводка и подсказки. Current — ситуация по последнему сообщению клиента
/// или «молчит»; All — все пять ситуаций, чтобы продавец мог выбрать сам.
/// </summary>
/// <summary>SalesPlaybook — действующая инструкция продаж (get_sales_playbook, 7.2); null — владелец ещё не утвердил.</summary>
public sealed record ConversationHintsResponse(
    HandoffSummaryResponse Summary,
    SituationHintResponse? Current,
    IReadOnlyList<SituationHintResponse> All,
    PlaybookItemsResponse? SalesPlaybook);
