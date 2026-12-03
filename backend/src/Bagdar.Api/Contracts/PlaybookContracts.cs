using Bagdar.Domain.Playbooks;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Версия инструкции продаж или кризиса: пункты по порядку (пункт N — Items[N-1]).</summary>
public sealed record PlaybookResponse(
    Guid Id,
    PlaybookType Type,
    int Version,
    IReadOnlyList<string> Items,
    string? Note,
    PlaybookStatus Status,
    string? ProposedByName,
    string? ActivatedByName,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset CreatedAt);

/// <summary>Действующая версия для ссылок на пункты: в кризисном центре и в подсказках продавцу.</summary>
public sealed record PlaybookItemsResponse(int Version, IReadOnlyList<string> Items);

/// <summary>Все версии вида, новые сверху, и заготовка для первой версии.</summary>
public sealed record PlaybookListResponse(PlaybookType Type, IReadOnlyList<PlaybookResponse> Versions, IReadOnlyList<string> Template);

/// <summary>Новая версия инструкции. Предлагают владелец и маркетолог, действует она только после активации владельцем.</summary>
public sealed record CreatePlaybookRequest(PlaybookType Type, IReadOnlyList<string> Items, string? Note);

public sealed class CreatePlaybookRequestValidator : AbstractValidator<CreatePlaybookRequest>
{
    public const int MaxItems = 50;

    public CreatePlaybookRequestValidator()
    {
        RuleFor(r => r.Type).IsInEnum().WithName("Вид инструкции");
        RuleFor(r => r.Items).NotNull().WithName("Пункты")
            .Must(items => items is { Count: > 0 and <= MaxItems }).WithMessage($"Нужен хотя бы один пункт и не больше {MaxItems}");
        RuleForEach(r => r.Items).NotEmpty().WithMessage("Пустой пункт: удалите его или заполните")
            .MaximumLength(1000).WithMessage("Пункт длиннее 1000 символов");
        RuleFor(r => r.Note).MaximumLength(1000).WithName("Что изменилось");
    }
}

/// <summary>Лимиты и параметры правил (NFR-12, 8.3.3) с расходом за текущий месяц.</summary>
public sealed record LimitsResponse(
    int? AiRequestsLimitMonthly,
    int? PaidMessagesLimitMonthly,
    int? MinSales,
    int? StopCycles,
    int? ScaleCycles,
    DateOnly MonthStart,
    int AiRequestsThisMonth,
    int PaidMessagesThisMonth,
    bool LimitReached);

/// <summary>Изменить лимиты и параметры правил. Null — без лимита / значение по умолчанию.</summary>
public sealed record UpdateLimitsRequest(int? AiRequestsLimitMonthly, int? PaidMessagesLimitMonthly, int? MinSales, int? StopCycles, int? ScaleCycles);

public sealed class UpdateLimitsRequestValidator : AbstractValidator<UpdateLimitsRequest>
{
    public UpdateLimitsRequestValidator()
    {
        RuleFor(r => r.AiRequestsLimitMonthly).InclusiveBetween(1, 10_000_000).When(r => r.AiRequestsLimitMonthly is not null).WithName("Лимит запросов к ИИ");
        RuleFor(r => r.PaidMessagesLimitMonthly).InclusiveBetween(1, 10_000_000).When(r => r.PaidMessagesLimitMonthly is not null).WithName("Лимит платных сообщений");
        RuleFor(r => r.MinSales).InclusiveBetween(1, 100).When(r => r.MinSales is not null).WithName("Минимум продаж для вывода");
        RuleFor(r => r.StopCycles).InclusiveBetween(1, 20).When(r => r.StopCycles is not null).WithName("Циклов до «остановить»");
        RuleFor(r => r.ScaleCycles).InclusiveBetween(1, 20).When(r => r.ScaleCycles is not null).WithName("Циклов до «масштабировать»");
    }
}
