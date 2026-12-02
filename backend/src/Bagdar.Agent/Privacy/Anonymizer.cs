using System.Text.RegularExpressions;

namespace Bagdar.Agent.Privacy;

/// <summary>
/// Обезличивание перед отправкой в модель (AI-7.1.1, NFR-03): имена, телефоны и email заменяются метками
/// [CLIENT_1], [PHONE_1], [EMAIL_1]. В ответе модели метки возвращаются обратно на сервере.
/// Один экземпляр — на один разговор с моделью, чтобы одинаковые значения получали одинаковые метки.
/// </summary>
public sealed partial class Anonymizer
{
    private readonly Dictionary<string, string> _labelToValue = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _valueToLabel = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);

    /// <summary>Заменить известные имена, телефоны и email. Имена короче двух букв не трогаются.</summary>
    public string Mask(string text, IEnumerable<string?> names)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(names);
        var result = Email().Replace(text, m => Label("EMAIL", m.Value));
        result = Phone().Replace(result, m => Label("PHONE", m.Value));

        foreach (var name in names.Where(n => n is { Length: >= 2 }).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n!.Length))
        {
            result = Regex.Replace(
                result,
                $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name!)}(?![\p{{L}}\p{{N}}])",
                _ => Label("CLIENT", name!),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));
        }

        return result;
    }

    /// <summary>Вернуть настоящие значения вместо меток. Незнакомые метки остаются как есть.</summary>
    public string Unmask(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return LabelPattern().Replace(text, m => _labelToValue.TryGetValue(m.Value, out var value) ? value : m.Value);
    }

    private string Label(string kind, string value)
    {
        if (_valueToLabel.TryGetValue(value, out var existing))
        {
            return existing;
        }

        var next = _counters.GetValueOrDefault(kind) + 1;
        _counters[kind] = next;
        var label = $"[{kind}_{next}]";
        _valueToLabel[value] = label;
        _labelToValue[label] = value;
        return label;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    // Телефон: от 10 цифр, допускаются +, пробелы, дефисы и скобки внутри
    [GeneratedRegex(@"(?<!\d)\+?\d(?:[\s\-()]*\d){9,14}(?!\d)")]
    private static partial Regex Phone();

    [GeneratedRegex(@"\[(?:CLIENT|PHONE|EMAIL)_\d+\]")]
    private static partial Regex LabelPattern();
}
