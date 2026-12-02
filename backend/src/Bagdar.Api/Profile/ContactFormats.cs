using System.Text;
using System.Text.RegularExpressions;

namespace Bagdar.Api.Profile;

/// <summary>
/// Приведение контактов бизнеса к одному виду (FR-101). Null — значение не распознано.
/// Пустая строка во входе означает «поле не заполнено» и обрабатывается до вызова.
/// </summary>
public static partial class ContactFormats
{
    /// <summary>
    /// Телефон в формате E.164: «+7 700 123 45 67», «8 (700) 123-45-67», «77001234567» → «+77001234567».
    /// Казахстанский номер из 11 цифр с 8 в начале считается +7.
    /// </summary>
    public static string? NormalizePhone(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var trimmed = input.Trim();
        var digits = new StringBuilder();
        foreach (var ch in trimmed)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (ch is not (' ' or '-' or '(' or ')' or '+' or '.'))
            {
                return null;
            }
        }

        if (trimmed.IndexOf('+', StringComparison.Ordinal) > 0)
        {
            return null;
        }

        var number = digits.ToString();
        if (!trimmed.StartsWith('+') && number.Length == 11 && number[0] == '8')
        {
            number = "7" + number[1..];
        }
        else if (!trimmed.StartsWith('+') && number.Length == 10 && number[0] == '7')
        {
            // 700 123 45 67 без кода страны
            number = "7" + number;
        }

        return number.Length is >= 10 and <= 15 && number[0] != '0' ? "+" + number : null;
    }

    /// <summary>Instagram: «@shop.astana», «instagram.com/shop.astana/», «https://www.instagram.com/shop.astana?igsh=…» → «shop.astana».</summary>
    public static string? NormalizeInstagram(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var handle = StripProfileUrl(input.Trim(), ["instagram.com/", "instagr.am/"]);
        return handle is not null && InstagramHandle().IsMatch(handle) && !handle.EndsWith('.') ? handle.ToLowerInvariant() : null;
    }

    /// <summary>Telegram: «@shop_bot», «t.me/shop_bot», «https://telegram.me/shop_bot» → «shop_bot».</summary>
    public static string? NormalizeTelegram(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var handle = StripProfileUrl(input.Trim(), ["t.me/", "telegram.me/"]);
        return handle is not null && TelegramHandle().IsMatch(handle) ? handle : null;
    }

    private static string? StripProfileUrl(string value, string[] hosts)
    {
        var rest = value;
        foreach (var prefix in new[] { "https://", "http://" })
        {
            if (rest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[prefix.Length..];
            }
        }

        if (rest.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            rest = rest[4..];
        }

        var fromUrl = false;
        foreach (var host in hosts)
        {
            if (rest.StartsWith(host, StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[host.Length..];
                fromUrl = true;
                break;
            }
        }

        if (fromUrl)
        {
            var end = rest.IndexOfAny(['/', '?', '#']);
            if (end >= 0)
            {
                // После имени допустим только хвост ссылки, а не вложенный путь
                if (rest[end] == '/' && rest[(end + 1)..].Trim('/').Length > 0)
                {
                    return null;
                }

                rest = rest[..end];
            }
        }
        else if (value.Contains('/', StringComparison.Ordinal))
        {
            return null;
        }

        return rest.StartsWith('@') ? rest[1..] : rest;
    }

    [GeneratedRegex("^[A-Za-z0-9._]{1,30}$")]
    private static partial Regex InstagramHandle();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{4,31}$")]
    private static partial Regex TelegramHandle();
}
