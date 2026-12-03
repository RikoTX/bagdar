using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Реплика прошлого диалога: role — user или assistant.</summary>
public sealed record AssistantTurnDto(string Role, string Text);

/// <summary>Вопрос Помощнику (FR-1401). History — последние реплики диалога на экране, сервер их не хранит.</summary>
public sealed record AssistantMessageRequest(string Message, IReadOnlyList<AssistantTurnDto>? History);

/// <summary>
/// Ответ Помощника. Declined — вопрос не про маркетинг и продажи бизнеса (FR-1402), Answer — фиксированный отказ сервера.
/// Tool — инструмент для кнопки запуска: market, unitEconomics, competitors, partners, sales, segments или null.
/// Failure — почему ответа нет (модель не подключена, недоступна или не прошла проверку); тогда Answer = null.
/// </summary>
public sealed record AssistantMessageResponse(string? Answer, string? Tool, bool Declined, string? Failure);

public sealed class AssistantMessageRequestValidator : AbstractValidator<AssistantMessageRequest>
{
    public const int MaxMessageLength = 2000;
    public const int MaxHistory = 10;

    public AssistantMessageRequestValidator()
    {
        RuleFor(r => r.Message).NotEmpty().MaximumLength(MaxMessageLength).WithName("Вопрос");
        RuleFor(r => r.History).Must(h => h is null || h.Count <= MaxHistory)
            .WithMessage($"История диалога — не больше {MaxHistory} реплик");
        RuleForEach(r => r.History).ChildRules(turn =>
        {
            turn.RuleFor(t => t.Role).Must(r => r is "user" or "assistant").WithMessage("Автор реплики: user или assistant");
            turn.RuleFor(t => t.Text).NotEmpty().MaximumLength(4000).WithName("Текст реплики");
        });
    }
}
