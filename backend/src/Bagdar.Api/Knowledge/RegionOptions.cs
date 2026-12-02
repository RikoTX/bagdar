namespace Bagdar.Api.Knowledge;

/// <summary>Регион работы сервиса (appsettings: Region). По его часовому поясу считается «сегодня» для акций.</summary>
public sealed class RegionOptions
{
    public const string SectionName = "Region";

    /// <summary>Часовой пояс IANA, например Asia/Almaty.</summary>
    public string TimeZoneId { get; set; } = string.Empty;

    public static bool IsValidTimeZone(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
