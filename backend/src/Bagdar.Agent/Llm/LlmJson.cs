using System.Text.Json;

namespace Bagdar.Agent.Llm;

/// <summary>Разбор JSON-ответа модели: снять обёртку ```json, взять строку или число из поля.</summary>
public static class LlmJson
{
    /// <summary>Модель иногда оборачивает JSON в ```json … ```. Возвращает текст с первой «{».</summary>
    public static string StripFences(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var json = output.Trim();
        if (json.StartsWith("```", StringComparison.Ordinal))
        {
            json = json.Trim('`');
            var brace = json.IndexOf('{', StringComparison.Ordinal);
            json = brace >= 0 ? json[brace..] : json;
        }

        return json;
    }

    /// <summary>Строковое поле без пробелов по краям; пустое или не строка — null.</summary>
    public static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } s && s.Trim().Length > 0
            ? s.Trim()
            : null;

    /// <summary>Целое поле; не число — null.</summary>
    public static int? WholeNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;
}
