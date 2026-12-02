using System.Globalization;
using System.Text.Json;
using Bagdar.Api.Contracts;

namespace Bagdar.Api.Profile;

/// <summary>График работы бизнеса (FR-101): семь дней с часами работы или выходным.</summary>
public static class BusinessSchedule
{
    /// <summary>Дни недели в порядке показа: понедельник — воскресенье.</summary>
    public static readonly IReadOnlyList<string> Days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Время в формате ЧЧ:ММ, от 00:00 до 23:59.</summary>
    public static bool IsTime(string? value) =>
        value is { Length: 5 } && TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>Ошибка в графике или null, если график корректный.</summary>
    public static string? Validate(IReadOnlyList<ScheduleDayDto> schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (schedule.Any(d => d is null || d.Day is null))
        {
            return "В графике должны быть все семь дней недели, каждый по одному разу";
        }

        if (schedule.Count != Days.Count || schedule.Select(d => d.Day).Distinct(StringComparer.Ordinal).Count() != Days.Count
            || schedule.Any(d => !Days.Contains(d.Day)))
        {
            return "В графике должны быть все семь дней недели, каждый по одному разу";
        }

        foreach (var day in schedule)
        {
            if (day.Closed)
            {
                continue;
            }

            if (!IsTime(day.Opens) || !IsTime(day.Closes))
            {
                return $"{DayName(day.Day)}: укажите время открытия и закрытия в формате 10:00";
            }

            if (string.CompareOrdinal(day.Opens, day.Closes) >= 0)
            {
                return $"{DayName(day.Day)}: время закрытия должно быть позже открытия";
            }
        }

        return null;
    }

    /// <summary>JSON для хранения: дни по порядку, у выходного нет часов.</summary>
    public static string Serialize(IReadOnlyList<ScheduleDayDto> schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var ordered = Days
            .Select(d => schedule.Single(s => s.Day == d))
            .Select(d => d.Closed ? new ScheduleDayDto(d.Day, true, null, null) : d)
            .ToList();
        return JsonSerializer.Serialize(ordered, Json);
    }

    public static IReadOnlyList<ScheduleDayDto>? Deserialize(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<List<ScheduleDayDto>>(json, Json);

    private static string DayName(string day) => day switch
    {
        "mon" => "Понедельник",
        "tue" => "Вторник",
        "wed" => "Среда",
        "thu" => "Четверг",
        "fri" => "Пятница",
        "sat" => "Суббота",
        "sun" => "Воскресенье",
        _ => day,
    };
}
