using System.Globalization;
using System.Text.RegularExpressions;

namespace Bagdar.Api.Content;

/// <summary>
/// Кодовые слова публикаций (FR-302, FR-1102): одно слово из букв и цифр, хранится в верхнем регистре.
/// В сообщении клиента ищется целым словом без учёта регистра.
/// </summary>
public static partial class CodeWords
{
    public static bool IsValid(string? value) => value is not null && Shape().IsMatch(value.Trim());

    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToUpper(CultureInfo.InvariantCulture);
    }

    /// <summary>Первое кодовое слово, которое встречается в тексте целым словом. Длинные проверяются раньше коротких.</summary>
    public static string? Find(string? text, IEnumerable<string> codeWords)
    {
        ArgumentNullException.ThrowIfNull(codeWords);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var words = Word().Matches(text).Select(m => m.Value.ToUpper(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        return codeWords.OrderByDescending(c => c.Length).FirstOrDefault(words.Contains);
    }

    [GeneratedRegex(@"^[\p{L}\p{N}]{3,40}$")]
    private static partial Regex Shape();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
