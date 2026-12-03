using System.Globalization;
using System.Text;

namespace Bagdar.Api.Products;

/// <summary>Поле каталога (FR-102), которое можно взять из столбца файла.</summary>
public enum CatalogField
{
    Name,
    Variant,
    Price,
    DirectCost,
    InStock,
    Description,
}

/// <summary>Товар из строки файла. Null — столбца нет в файле, значение не меняется.</summary>
public sealed record CatalogRow(int RowNumber, string Name, string? Variant, long Price, long? DirectCost, bool? InStock, string? Description);

/// <summary>Ошибка в строке файла: номер строки как в Excel и понятная причина.</summary>
public sealed record CatalogRowError(int RowNumber, string Message);

/// <summary>Разобранный файл: какие столбцы узнали, какие нет, товары и ошибки по строкам.</summary>
public sealed record CatalogParseResult(
    IReadOnlyDictionary<CatalogField, string> Columns,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<CatalogRow> Rows,
    IReadOnlyList<CatalogRowError> Errors);

/// <summary>
/// Разбор каталога из таблицы (FR-103). Столбцы узнаются по названию в любом порядке — так подходит
/// выгрузка из Kaspi, 1С, МойСклад или своя таблица: «Наименование», «Цена, ₸», «Закупочная цена», «Остаток».
/// Обязательны название и цена. Строки с ошибками пропускаются, остальные импортируются.
/// </summary>
public static class CatalogParser
{
    public const int MaxRows = 5000;
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 2000;

    // Порядок важен: «Цена закупки» должна стать себестоимостью раньше, чем совпадёт с «Цена»
    private static readonly (CatalogField Field, string[] Prefixes)[] Synonyms =
    [
        (CatalogField.DirectCost, ["себестоимость", "закупочн", "закупк", "ценазакуп", "прямыезатрат", "затраты", "стоимостьзакуп", "cost", "purchaseprice", "өзіндікқұн"]),
        (CatalogField.Price, ["цена", "розничнаяцена", "стоимость", "price", "баға"]),
        (CatalogField.Variant, ["вариант", "вариация", "модификац", "размер", "цвет", "variant", "size", "color", "нұсқа"]),
        (CatalogField.InStock, ["вналичии", "наличие", "остаток", "остатки", "количество", "колво", "склад", "stock", "instock", "qty", "quantity", "available"]),
        (CatalogField.Description, ["описание", "description", "комментарий", "сипаттама"]),
        (CatalogField.Name, ["название", "наименование", "товар", "продукт", "услуга", "name", "product", "title", "item", "атауы", "тауар"]),
    ];

    // Служебные столбцы выгрузок: их не принимаем за название или цену
    private static readonly string[] ServicePrefixes =
        ["артикул", "код", "штрихкод", "баркод", "sku", "barcode", "code", "категор", "группа", "товарнаягруппа", "бренд", "brand", "category", "едизм", "единица"];

    private static readonly HashSet<string> UnitWords = ["тг", "тенге", "kzt", "руб", "шт"];

    private static readonly HashSet<string> Yes = ["да", "есть", "вналичии", "yes", "y", "true", "+", "иә", "бар"];

    private static readonly HashSet<string> No = ["нет", "нетвналичии", "no", "n", "false", "-", "жоқ"];

    /// <summary>Нормализует заголовок: строчные буквы без пробелов, знаков и единиц («Цена, ₸» → «цена»).</summary>
    public static string NormalizeHeader(string header)
    {
        ArgumentNullException.ThrowIfNull(header);
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var ch in header.ToLowerInvariant().Replace('ё', 'е'))
        {
            if (char.IsLetterOrDigit(ch))
            {
                word.Append(ch);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return string.Concat(words.Where(w => !UnitWords.Contains(w)));
    }

    public static CatalogField? MatchHeader(string header)
    {
        var normalized = NormalizeHeader(header);
        if (normalized.Length == 0 || normalized == "id" || ServicePrefixes.Any(p => normalized.StartsWith(p, StringComparison.Ordinal)))
        {
            return null;
        }

        foreach (var (field, prefixes) in Synonyms)
        {
            if (prefixes.Any(p => normalized.StartsWith(p, StringComparison.Ordinal)))
            {
                return field;
            }
        }

        return null;
    }

    /// <summary>Разбирает таблицу. Ошибка формата (нет нужных столбцов, слишком много строк) — в <see cref="CatalogFileException"/>.</summary>
    public static CatalogParseResult Parse(IReadOnlyList<string[]> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var headerIndex = -1;
        for (var i = 0; i < table.Count; i++)
        {
            if (!IsEmpty(table[i]))
            {
                headerIndex = i;
                break;
            }
        }

        if (headerIndex < 0)
        {
            throw new CatalogFileException("Файл пустой. Первая строка — заголовки столбцов, дальше по товару в строке");
        }

        var header = table[headerIndex];
        var columns = new Dictionary<CatalogField, int>();
        var ignored = new List<string>();
        for (var c = 0; c < header.Length; c++)
        {
            var title = header[c].Trim();
            if (title.Length == 0)
            {
                continue;
            }

            if (MatchHeader(title) is { } field && !columns.ContainsKey(field))
            {
                columns[field] = c;
            }
            else
            {
                ignored.Add(title);
            }
        }

        if (!columns.ContainsKey(CatalogField.Name) || !columns.ContainsKey(CatalogField.Price))
        {
            var found = string.Join(", ", header.Where(h => h.Trim().Length > 0).Select(h => $"«{h.Trim()}»"));
            throw new CatalogFileException(
                $"Не найдены обязательные столбцы «Название» и «Цена». В первой строке файла: {(found.Length > 0 ? found : "пусто")}. Скачайте пример и сверьте заголовки");
        }

        var dataRows = table.Count - headerIndex - 1;
        if (dataRows > MaxRows)
        {
            throw new CatalogFileException($"В файле {dataRows} строк, за один раз можно загрузить до {MaxRows}. Разбейте файл на части");
        }

        var rows = new List<CatalogRow>();
        var errors = new List<CatalogRowError>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = headerIndex + 1; i < table.Count; i++)
        {
            var cells = table[i];
            if (IsEmpty(cells))
            {
                continue;
            }

            // Номер строки как в Excel: с единицы, заголовок тоже считается
            var rowNumber = i + 1;
            var row = ParseRow(cells, columns, rowNumber, out var error);
            if (row is null)
            {
                errors.Add(new CatalogRowError(rowNumber, error!));
                continue;
            }

            if (string.Equals(row.Name, CatalogTemplate.PlaceholderName, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new CatalogRowError(rowNumber, "Это строка-пример из шаблона — замените её своим товаром"));
                continue;
            }

            var key = ProductKey(row.Name, row.Variant);
            if (seen.TryGetValue(key, out var firstRow))
            {
                errors.Add(new CatalogRowError(rowNumber, $"Повтор товара из строки {firstRow}, строка пропущена"));
                continue;
            }

            seen[key] = rowNumber;
            rows.Add(row);
        }

        var columnTitles = columns.ToDictionary(c => c.Key, c => header[c.Value].Trim());
        return new CatalogParseResult(columnTitles, ignored, rows, errors);
    }

    /// <summary>Ключ товара для сопоставления с каталогом: название и вариант без учёта регистра и лишних пробелов.</summary>
    public static string ProductKey(string name, string? variant) =>
        $"{Collapse(name).ToLowerInvariant()}\u001f{Collapse(variant ?? string.Empty).ToLowerInvariant()}";

    /// <summary>Сумма в тенге: «12 500», «12 500 ₸», «12500,50», «1,500», «1.250.000». Округляется до тенге.</summary>
    public static bool TryParseMoney(string text, out long tenge)
    {
        tenge = 0;
        var cleaned = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch) || ch is ',' or '.' or '-')
            {
                cleaned.Append(ch);
            }
            else if (!char.IsWhiteSpace(ch) && !char.IsLetter(ch) && ch != '₸' && ch != '\'')
            {
                return false;
            }
        }

        var s = cleaned.ToString();
        if (s.Length == 0 || s.Count(c => c == '-') > 1 || (s.Contains('-', StringComparison.Ordinal) && s[0] != '-'))
        {
            return false;
        }

        s = NormalizeSeparators(s);
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (value > long.MaxValue / 2)
        {
            return false;
        }

        tenge = (long)Math.Round(value, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>Наличие: да/нет, есть/нет, 1/0 или остаток числом (больше нуля — в наличии).</summary>
    public static bool TryParseStock(string text, out bool inStock)
    {
        var normalized = NormalizeHeader(text);
        if (Yes.Contains(normalized) || text.Trim() == "+")
        {
            inStock = true;
            return true;
        }

        if (No.Contains(normalized) || text.Trim() == "-")
        {
            inStock = false;
            return true;
        }

        if (TryParseMoney(text, out var quantity) && quantity >= 0)
        {
            inStock = quantity > 0;
            return true;
        }

        inStock = false;
        return false;
    }

    private static CatalogRow? ParseRow(string[] cells, Dictionary<CatalogField, int> columns, int rowNumber, out string? error)
    {
        error = null;
        string? Cell(CatalogField field) =>
            columns.TryGetValue(field, out var index) ? (index < cells.Length ? cells[index].Trim() : string.Empty) : null;

        var name = Collapse(Cell(CatalogField.Name) ?? string.Empty);
        if (name.Length == 0)
        {
            error = "Не указано название";
            return null;
        }

        if (name.Length > MaxNameLength)
        {
            error = $"Название длиннее {MaxNameLength} символов";
            return null;
        }

        var variant = Cell(CatalogField.Variant) is { Length: > 0 } v ? Collapse(v) : null;
        if (variant is { Length: > MaxNameLength })
        {
            error = $"Вариант длиннее {MaxNameLength} символов";
            return null;
        }

        var priceText = Cell(CatalogField.Price)!;
        if (priceText.Length == 0)
        {
            error = $"«{name}»: не указана цена";
            return null;
        }

        if (!TryParseMoney(priceText, out var price) || price < 0)
        {
            error = $"«{name}»: цена «{priceText}» — не число или меньше нуля";
            return null;
        }

        long? cost = null;
        if (Cell(CatalogField.DirectCost) is { } costText)
        {
            if (costText.Length == 0)
            {
                cost = 0;
            }
            else if (!TryParseMoney(costText, out var parsedCost) || parsedCost < 0)
            {
                error = $"«{name}»: себестоимость «{costText}» — не число или меньше нуля";
                return null;
            }
            else
            {
                cost = parsedCost;
            }
        }

        bool? inStock = null;
        if (Cell(CatalogField.InStock) is { Length: > 0 } stockText)
        {
            if (!TryParseStock(stockText, out var parsedStock))
            {
                error = $"«{name}»: наличие «{stockText}» не понятно — укажите да/нет или остаток числом";
                return null;
            }

            inStock = parsedStock;
        }

        var description = Cell(CatalogField.Description) is { Length: > 0 } d ? d : null;
        if (description is { Length: > MaxDescriptionLength })
        {
            error = $"«{name}»: описание длиннее {MaxDescriptionLength} символов";
            return null;
        }

        return new CatalogRow(rowNumber, name, variant, price, cost, inStock, description);
    }

    private static string NormalizeSeparators(string s)
    {
        var lastComma = s.LastIndexOf(',');
        var lastDot = s.LastIndexOf('.');
        if (lastComma >= 0 && lastDot >= 0)
        {
            // Есть оба знака: последний — дробная часть, остальные — разделители тысяч
            var decimalSeparator = lastComma > lastDot ? ',' : '.';
            var thousands = decimalSeparator == ',' ? "." : ",";
            return s.Replace(thousands, string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }

        var separator = lastComma >= 0 ? ',' : lastDot >= 0 ? '.' : '\0';
        if (separator == '\0')
        {
            return s;
        }

        var parts = s.Split(separator);
        // «1,500» и «1.250.000» — разделители тысяч; «12,5» и «12500,00» — дробная часть
        var isThousands = parts.Length > 2 || (parts.Length == 2 && parts[1].Length == 3 && parts[0].TrimStart('-').Length is > 0 and <= 3);
        return isThousands ? string.Concat(parts) : s.Replace(',', '.');
    }

    private static bool IsEmpty(string[] cells) => cells.All(c => string.IsNullOrWhiteSpace(c));

    internal static string Collapse(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
