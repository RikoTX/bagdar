using Bagdar.Api.Profile;
using Bagdar.Domain.Businesses;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>День графика: day — mon…sun; у рабочего дня часы в формате ЧЧ:ММ, у выходного closed = true.</summary>
public sealed record ScheduleDayDto(string Day, bool Closed, string? Opens, string? Closes);

/// <summary>
/// Профиль бизнеса — база знаний агента (FR-101). FieldUpdatedAt — когда менялось каждое поле (FR-106):
/// агент ссылается на поле как на источник, например business.delivery.
/// </summary>
public sealed record BusinessProfileResponse(
    Guid Id,
    string Name,
    string? Niche,
    string? City,
    string? WhatsAppNumber,
    string? Instagram,
    string? Telegram,
    IReadOnlyList<ScheduleDayDto>? Schedule,
    string? Delivery,
    string? Payment,
    BusinessTone? Tone,
    IReadOnlyList<string> Languages,
    IReadOnlyDictionary<string, DateTimeOffset> FieldUpdatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Полная замена профиля. Пустая строка или null — поле не заполнено. Контакты принимаются в любом привычном виде
/// («8 700 123 45 67», «@shop», ссылка на профиль) и сохраняются в одном формате.
/// </summary>
public sealed record UpdateBusinessProfileRequest(
    string Name,
    string? Niche,
    string? City,
    string? WhatsAppNumber,
    string? Instagram,
    string? Telegram,
    IReadOnlyList<ScheduleDayDto>? Schedule,
    string? Delivery,
    string? Payment,
    BusinessTone? Tone,
    IReadOnlyList<string>? Languages);

/// <summary>
/// Этап самостоятельности агента (5.2): 1 — Помощник, 2 — Полуавтомат, 3 — Автомат.
/// AgentEnabled — задан ли на сервере ключ модели ИИ: без него агент молчит и отвечают люди.
/// Off — владелец выключил агента для всего бизнеса.
/// </summary>
public sealed record AutonomyResponse(int Stage, bool AgentEnabled, bool Off);

/// <summary>Сменить этап и (или) выключить агента. Off не передан — остаётся как был.</summary>
public sealed record SetAutonomyRequest(int Stage, bool? Off = null);

public sealed class SetAutonomyRequestValidator : AbstractValidator<SetAutonomyRequest>
{
    public SetAutonomyRequestValidator()
    {
        RuleFor(r => r.Stage).InclusiveBetween(1, 3).WithMessage("Этап: 1 — Помощник, 2 — Полуавтомат, 3 — Автомат");
    }
}

public sealed class UpdateBusinessProfileRequestValidator : AbstractValidator<UpdateBusinessProfileRequest>
{
    public static readonly IReadOnlyList<string> SupportedLanguages = ["ru", "kk"];

    public UpdateBusinessProfileRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200).WithName("Название");
        RuleFor(r => r.Niche).MaximumLength(200).WithName("Ниша");
        RuleFor(r => r.City).MaximumLength(100).WithName("Город");
        RuleFor(r => r.WhatsAppNumber)
            .Must(v => string.IsNullOrWhiteSpace(v) || ContactFormats.NormalizePhone(v) is not null)
            .WithMessage("Номер WhatsApp не распознан. Пример: +7 700 123 45 67");
        RuleFor(r => r.Instagram)
            .Must(v => string.IsNullOrWhiteSpace(v) || ContactFormats.NormalizeInstagram(v) is not null)
            .WithMessage("Instagram не распознан. Укажите @имя аккаунта или ссылку на профиль");
        RuleFor(r => r.Telegram)
            .Must(v => string.IsNullOrWhiteSpace(v) || ContactFormats.NormalizeTelegram(v) is not null)
            .WithMessage("Telegram не распознан. Укажите @имя (от 5 символов, латиница, цифры, _) или ссылку t.me");
        RuleFor(r => r.Delivery).MaximumLength(2000).WithName("Доставка");
        RuleFor(r => r.Payment).MaximumLength(2000).WithName("Оплата");
        RuleFor(r => r.Tone).IsInEnum().WithName("Тон общения");
        RuleFor(r => r.Schedule)
            .Must(s => s is null || BusinessSchedule.Validate(s) is null)
            .WithMessage((_, s) => s is null ? string.Empty : BusinessSchedule.Validate(s) ?? string.Empty)
            .OverridePropertyName("schedule");
        RuleFor(r => r.Languages)
            .Must(l => l is null || (l.All(SupportedLanguages.Contains) && l.Distinct(StringComparer.Ordinal).Count() == l.Count))
            .WithMessage("Языки: ru и kk, без повторов");
    }
}
