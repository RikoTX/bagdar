using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Profile;

/// <summary>
/// Поля профиля, у которых хранится дата изменения (FR-106). Имена совпадают с полями ответа API:
/// агент ссылается на них как на источник — business.delivery, business.schedule.
/// </summary>
public static class BusinessProfileFields
{
    public const string Name = "name";
    public const string Niche = "niche";
    public const string City = "city";
    public const string WhatsAppNumber = "whatsAppNumber";
    public const string Instagram = "instagram";
    public const string Telegram = "telegram";
    public const string Schedule = "schedule";
    public const string Delivery = "delivery";
    public const string Payment = "payment";
    public const string Tone = "tone";
    public const string Languages = "languages";

    /// <summary>Значения полей профиля в виде строк для сравнения и журнала. Null — поле не заполнено.</summary>
    public static IReadOnlyDictionary<string, string?> Snapshot(Business business)
    {
        ArgumentNullException.ThrowIfNull(business);
        return new Dictionary<string, string?>
        {
            [Name] = business.Name,
            [Niche] = business.Niche,
            [City] = business.City,
            [WhatsAppNumber] = business.WhatsAppNumber,
            [Instagram] = business.InstagramUsername,
            [Telegram] = business.TelegramUsername,
            [Schedule] = business.ScheduleJson,
            [Delivery] = business.Delivery,
            [Payment] = business.Payment,
            [Tone] = business.Tone?.ToString(),
            [Languages] = business.Languages.Count == 0 ? null : string.Join(',', business.Languages),
        };
    }

    /// <summary>Поля, значение которых изменилось.</summary>
    public static IReadOnlyList<string> Changed(IReadOnlyDictionary<string, string?> before, IReadOnlyDictionary<string, string?> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return after.Keys.Where(k => !string.Equals(before.GetValueOrDefault(k), after[k], StringComparison.Ordinal)).ToList();
    }
}

/// <summary>Профиль бизнеса (FR-101): то, на что агент опирается в ответах клиентам. Менять может только владелец.</summary>
public sealed class BusinessProfileService(BagdarDbContext db, TimeProvider timeProvider, Bagdar.Agent.Llm.ILlmClient llm)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<OperationResult<BusinessProfileResponse>> GetAsync(CancellationToken ct)
    {
        // Глобальный фильтр оставляет только бизнес из сессии
        var business = await db.Businesses.AsNoTracking().SingleOrDefaultAsync(ct);
        return business is null ? OperationError.NotFound("Бизнес не найден") : ToResponse(business);
    }

    /// <summary>Полная замена профиля. Даты изменения ставятся только полям, значение которых действительно поменялось.</summary>
    public async Task<OperationResult<BusinessProfileResponse>> UpdateAsync(UpdateBusinessProfileRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var business = await db.Businesses.SingleOrDefaultAsync(ct);
        if (business is null)
        {
            return OperationError.NotFound("Бизнес не найден");
        }

        var before = BusinessProfileFields.Snapshot(business);

        business.Name = request.Name.Trim();
        business.Niche = Clean(request.Niche);
        business.City = Clean(request.City);
        business.WhatsAppNumber = Clean(request.WhatsAppNumber) is { } phone ? ContactFormats.NormalizePhone(phone) : null;
        business.InstagramUsername = Clean(request.Instagram) is { } instagram ? ContactFormats.NormalizeInstagram(instagram) : null;
        business.TelegramUsername = Clean(request.Telegram) is { } telegram ? ContactFormats.NormalizeTelegram(telegram) : null;
        business.ScheduleJson = request.Schedule is { } schedule ? BusinessSchedule.Serialize(schedule) : null;
        business.Delivery = Clean(request.Delivery);
        business.Payment = Clean(request.Payment);
        business.Tone = request.Tone;
        business.Languages = UpdateBusinessProfileRequestValidator.SupportedLanguages
            .Where(l => request.Languages?.Contains(l) == true)
            .ToList();

        var after = BusinessProfileFields.Snapshot(business);
        var changed = BusinessProfileFields.Changed(before, after);
        if (changed.Count == 0)
        {
            return ToResponse(business);
        }

        var now = timeProvider.GetUtcNow();
        var updatedAt = ReadFieldDates(business);
        foreach (var field in changed)
        {
            updatedAt[field] = now;
        }

        business.FieldUpdatedAtJson = JsonSerializer.Serialize(updatedAt, Json);

        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "business.profile_updated",
            ObjectType = "business",
            ObjectId = business.Id,
            BeforeJson = JsonSerializer.Serialize(changed.ToDictionary(f => f, f => before[f]), Json),
            AfterJson = JsonSerializer.Serialize(changed.ToDictionary(f => f, f => after[f]), Json),
        });
        await db.SaveChangesAsync(ct);

        return ToResponse(business);
    }

    public async Task<OperationResult<AutonomyResponse>> GetAutonomyAsync(CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().SingleOrDefaultAsync(ct);
        return business is null ? OperationError.NotFound("Бизнес не найден") : ToAutonomy(business);
    }

    /// <summary>
    /// Этап самостоятельности агента (5.2) и выключение агента для всего бизнеса.
    /// Меняет только владелец, смена пишется в журнал (HR-5.2.3).
    /// </summary>
    public async Task<OperationResult<AutonomyResponse>> SetAutonomyAsync(int stage, bool? off, Guid userId, CancellationToken ct)
    {
        var business = await db.Businesses.SingleOrDefaultAsync(ct);
        if (business is null)
        {
            return OperationError.NotFound("Бизнес не найден");
        }

        var newOff = off ?? business.AgentOff;
        if (business.AutonomyStage != stage || business.AgentOff != newOff)
        {
            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.User,
                ActorUserId = userId,
                Action = "business.autonomy_changed",
                ObjectType = "business",
                ObjectId = business.Id,
                BeforeJson = JsonSerializer.Serialize(new { stage = business.AutonomyStage, off = business.AgentOff }, Json),
                AfterJson = JsonSerializer.Serialize(new { stage, off = newOff }, Json),
            });
            business.AutonomyStage = stage;
            business.AgentOff = newOff;
            await db.SaveChangesAsync(ct);
        }

        return ToAutonomy(business);
    }

    private AutonomyResponse ToAutonomy(Business b) => new(b.AutonomyStage, llm.IsConfigured, b.AgentOff);

    private static BusinessProfileResponse ToResponse(Business b)
    {
        var fieldDates = ReadFieldDates(b);

        // Название задаётся при регистрации: до первой правки его дата — дата создания бизнеса
        fieldDates.TryAdd(BusinessProfileFields.Name, b.CreatedAt);

        return new BusinessProfileResponse(
            b.Id,
            b.Name,
            b.Niche,
            b.City,
            b.WhatsAppNumber,
            b.InstagramUsername,
            b.TelegramUsername,
            BusinessSchedule.Deserialize(b.ScheduleJson),
            b.Delivery,
            b.Payment,
            b.Tone,
            b.Languages,
            fieldDates,
            b.UpdatedAt);
    }

    private static Dictionary<string, DateTimeOffset> ReadFieldDates(Business b) =>
        string.IsNullOrWhiteSpace(b.FieldUpdatedAtJson)
            ? []
            : JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(b.FieldUpdatedAtJson, Json) ?? [];

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
