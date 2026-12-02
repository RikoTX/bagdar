using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Вопрос и ответ из FAQ бизнеса (FR-104). UpdatedAt — дата последнего изменения (FR-106).</summary>
public sealed record FaqItemResponse(Guid Id, string Question, string Answer, string Language, DateTimeOffset UpdatedAt);

/// <summary>Создание или полная замена вопроса FAQ. Language — ru или kk.</summary>
public sealed record FaqItemRequest(string Question, string Answer, string Language);

/// <summary>Статус акции на сегодня по времени региона: идёт, ещё не началась, закончилась.</summary>
public enum PromotionStatus
{
    Active,
    Scheduled,
    Ended,
}

/// <summary>Акция (9.1). Агент упоминает скидки и акции только отсюда (7.4). Даты включительно.</summary>
public sealed record PromotionResponse(
    Guid Id,
    string Title,
    string Terms,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    PromotionStatus Status,
    DateTimeOffset UpdatedAt);

/// <summary>Создание или полная замена акции. Без StartsOn — действует сразу, без EndsOn — бессрочно.</summary>
public sealed record PromotionRequest(string Title, string Terms, DateOnly? StartsOn, DateOnly? EndsOn);

public sealed class FaqItemRequestValidator : AbstractValidator<FaqItemRequest>
{
    public FaqItemRequestValidator()
    {
        RuleFor(r => r.Question).NotEmpty().MaximumLength(500).WithName("Вопрос");
        RuleFor(r => r.Answer).NotEmpty().MaximumLength(2000).WithName("Ответ");
        RuleFor(r => r.Language)
            .Must(l => UpdateBusinessProfileRequestValidator.SupportedLanguages.Contains(l))
            .WithMessage("Язык: ru или kk");
    }
}

public sealed class PromotionRequestValidator : AbstractValidator<PromotionRequest>
{
    public PromotionRequestValidator()
    {
        RuleFor(r => r.Title).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.Terms).NotEmpty().MaximumLength(1000).WithName("Условия");
        RuleFor(r => r.EndsOn)
            .GreaterThanOrEqualTo(r => r.StartsOn)
            .When(r => r.StartsOn is not null && r.EndsOn is not null)
            .WithMessage("Дата окончания не может быть раньше даты начала");
    }
}
