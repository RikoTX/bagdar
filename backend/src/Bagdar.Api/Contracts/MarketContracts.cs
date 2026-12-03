using Bagdar.Calc.Rules;
using Bagdar.Domain.Market;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Значение критерия: Number — для числовых критериев, Text — для текстовых. Источник и дата обязательны (FR-704).</summary>
public sealed record CompetitorValueDto(CompetitorCriterion Criterion, decimal? Number, string? Text, DataSource Source, DateOnly CheckedOn);

/// <summary>Создание или полная замена строки сравнения. Критерии, которых нет в Values, удаляются.</summary>
public sealed record CompetitorRequest(string Name, string? Account, IReadOnlyList<CompetitorValueDto> Values);

/// <summary>Строка сравнения: конкурент или сам бизнес (IsSelf).</summary>
public sealed record CompetitorResponse(
    Guid Id,
    string Name,
    string? Account,
    bool IsSelf,
    IReadOnlyList<CompetitorValueDto> Values,
    DateTimeOffset UpdatedAt);

/// <summary>Кандидат в партнёры. SharedAudience = null — специалист ещё не оценил общую аудиторию (FR-803).</summary>
public sealed record PartnerRequest(
    string Name,
    string? Account,
    string? Niche,
    string? City,
    int? SharedAudience,
    int NotCompetitor,
    int SameCity,
    int Engagement,
    int Reputation,
    string? Notes);

/// <summary>Предложение о коллаборации: текст человека и статус. Отправляет человек вне системы (FR-804).</summary>
public sealed record PartnerProposalRequest(string? Text, PartnerProposalStatus Status);

/// <summary>
/// Кандидат с итогом. Total и Decision считает код (FR-802); null — пока не оценена общая аудитория,
/// кроме прямого конкурента: он исключается сразу.
/// </summary>
public sealed record PartnerResponse(
    Guid Id,
    string Name,
    string? Account,
    string? Niche,
    string? City,
    int? SharedAudience,
    int? SharedAudienceSuggested,
    string? SharedAudienceReason,
    int NotCompetitor,
    int SameCity,
    int Engagement,
    int Reputation,
    string? Notes,
    int? Total,
    PartnerDecision? Decision,
    PartnerProposalStatus ProposalStatus,
    string? ProposalDraft,
    string? ProposalText,
    DateTimeOffset UpdatedAt);

/// <summary>Итог запроса к ИИ по партнёру. Failure — почему ИИ не помог; запись при этом не меняется.</summary>
public sealed record PartnerAiResponse(PartnerResponse Partner, string? Failure);

public sealed class CompetitorRequestValidator : AbstractValidator<CompetitorRequest>
{
    /// <summary>Критерии с числом; остальные — текст.</summary>
    public static readonly IReadOnlySet<CompetitorCriterion> Numeric = new HashSet<CompetitorCriterion>
    {
        CompetitorCriterion.Followers,
        CompetitorCriterion.PostsPerWeek,
        CompetitorCriterion.EngagementRate,
        CompetitorCriterion.ResponseMinutes,
    };

    public CompetitorRequestValidator(TimeProvider time)
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.Account).MaximumLength(300).WithName("Аккаунт или ссылка");
        RuleFor(r => r.Values).NotNull()
            .Must(v => v.Select(x => x.Criterion).Distinct().Count() == v.Count)
            .WithMessage("Каждый критерий можно указать один раз");
        RuleForEach(r => r.Values).ChildRules(value =>
        {
            value.RuleFor(v => v.Criterion).IsInEnum();
            value.RuleFor(v => v.Source).IsInEnum().WithMessage("Укажите источник значения");
            value.RuleFor(v => v.CheckedOn)
                .Must(d => d <= DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(1))
                .WithMessage("Дата проверки не может быть в будущем");
            value.When(v => Numeric.Contains(v.Criterion), () =>
            {
                value.RuleFor(v => v.Number).NotNull().GreaterThanOrEqualTo(0).WithMessage("Нужно число не меньше нуля");
                value.RuleFor(v => v.Number).LessThanOrEqualTo(100)
                    .When(v => v.Criterion == CompetitorCriterion.EngagementRate)
                    .WithMessage("Вовлечённость — проценты от 0 до 100");
            }).Otherwise(() =>
            {
                value.RuleFor(v => v.Text).NotEmpty().MaximumLength(500).WithMessage("Нужен текст до 500 символов");
            });
        });
    }
}

public sealed class PartnerRequestValidator : AbstractValidator<PartnerRequest>
{
    public PartnerRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.Account).MaximumLength(300).WithName("Аккаунт или ссылка");
        RuleFor(r => r.Niche).MaximumLength(200).WithName("Чем занимается");
        RuleFor(r => r.City).MaximumLength(100).WithName("Город");
        RuleFor(r => r.Notes).MaximumLength(1000).WithName("Заметки");
        RuleFor(r => r.SharedAudience).InclusiveBetween(0, PartnerRules.MaxCriterionScore).When(r => r.SharedAudience is not null)
            .WithMessage("Общая аудитория — от 0 до 2 баллов");
        RuleFor(r => r.NotCompetitor).InclusiveBetween(0, PartnerRules.MaxCriterionScore).WithMessage("«Не конкурент» — от 0 до 2 баллов");
        RuleFor(r => r.SameCity).InclusiveBetween(0, PartnerRules.MaxCriterionScore).WithMessage("«Тот же город» — от 0 до 2 баллов");
        RuleFor(r => r.Engagement).InclusiveBetween(0, PartnerRules.MaxCriterionScore).WithMessage("Вовлечённость — от 0 до 2 баллов");
        RuleFor(r => r.Reputation).InclusiveBetween(0, PartnerRules.MaxCriterionScore).WithMessage("Репутация — от 0 до 2 баллов");
    }
}

public sealed class PartnerProposalRequestValidator : AbstractValidator<PartnerProposalRequest>
{
    public PartnerProposalRequestValidator()
    {
        RuleFor(r => r.Status).IsInEnum();
        RuleFor(r => r.Text).MaximumLength(2000).WithName("Текст предложения");
        RuleFor(r => r.Text).NotEmpty()
            .When(r => r.Status is PartnerProposalStatus.Sent or PartnerProposalStatus.Accepted or PartnerProposalStatus.Declined)
            .WithMessage("Перед отметкой «отправлено» сохраните текст предложения");
    }
}
