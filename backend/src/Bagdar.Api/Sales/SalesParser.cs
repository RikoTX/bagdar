using System.Globalization;
using System.Text;
using Bagdar.Api.Products;

namespace Bagdar.Api.Sales;

/// <summary>Поле продажи, которое можно взять из столбца файла.</summary>
public enum SalesField
{
    Date,
    OrderNumber,
    Customer,
    Product,
    Variant,
    Quantity,
    Amount,
    UnitPrice,
    Cost,
    Channel,
    Status,
}

/// <summary>Строка продажи из файла. Суммы — в целых тенге.</summary>
public sealed record ParsedSale(
    int RowNumber,
    DateOnly SoldOn,
    string? OrderNumber,
    string? Customer,
    string ProductName,
    string? Variant,
    decimal Quantity,
    long Amount,
    long? Cost,
    string? Channel);

/// <summary>
/// Разобранный файл продаж: узнанные столбцы, продажи, строки с ошибками и строки отменённых или возвращённых заказов.
/// Отмена — не ошибка данных, поэтому идёт отдельным списком.
/// </summary>
public sealed record SalesParseResult(
    IReadOnlyDictionary<SalesField, string> Columns,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<ParsedSale> Rows,
    IReadOnlyList<CatalogRowError> Errors,
    IReadOnlyList<int> CancelledRows)
{
    /// <summary>Все непустые заголовки файла по порядку — из них человек выбирает столбец для поля (FR-502).</summary>
    public IReadOnlyList<string> Headers { get; init; } = [];

    /// <summary>Значения сопоставленных столбцов в строках с ошибками — чтобы исправить их на экране (FR-504).</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<SalesField, string>> ErrorRowValues { get; init; } =
        new Dictionary<int, IReadOnlyDictionary<SalesField, string>>();

    /// <summary>Строки, которые человек исключил перед загрузкой.</summary>
    public IReadOnlyList<int> ExcludedRows { get; init; } = [];
}

/// <summary>
/// Решения человека перед загрузкой (FR-502, FR-504): какой столбец файла чем считать, исправленные значения
/// в строках (номер строки как в Excel → поле → значение) и исключённые строки.
/// </summary>
public sealed record SalesParseOptions(
    IReadOnlyDictionary<SalesField, string>? Mapping,
    IReadOnlyDictionary<int, IReadOnlyDictionary<SalesField, string>>? Fixes,
    IReadOnlySet<int>? Excluded);

/// <summary>
/// Разбор таблицы продаж (FR-501, FR-503). Одна строка — одна позиция заказа. Столбцы узнаются по названию
/// в любом порядке, поэтому подходит выгрузка заказов Kaspi, 1С, МойСклад или своя таблица.
/// Обязательны дата, товар и сумма (или цена). Проверки с номером строки: пропуски, повторы, отрицательные
/// и нечисловые суммы, даты вне периода. Отменённые и возвращённые заказы не учитываются.
/// </summary>
public static class SalesParser
{
    public const int MaxRows = 50_000;

    private static readonly DateOnly MinDate = new(2000, 1, 1);

    // Порядок важен: «Цена закупки» — себестоимость, «Дата заказа» — дата, «Номер телефона» — клиент, «Сумма заказа» — сумма
    private static readonly (SalesField Field, string[] Prefixes)[] Synonyms =
    [
        // «Деньги» начинается с «день» — иначе стал бы датой
        (SalesField.Amount, ["деньг"]),
        (SalesField.Cost, ["себестоимость", "закупочн", "закупк", "ценазакуп", "стоимостьзакуп", "затраты", "cost"]),
        (SalesField.Date, ["дата", "date", "день", "күні", "created", "время"]),
        (SalesField.Status, ["статус", "состояние", "status"]),
        (SalesField.Customer, ["клиент", "номертелефон", "имяклиент", "покупатель", "телефон", "контакт", "customer", "client", "buyer", "phone", "сатыпалушы"]),
        (SalesField.OrderNumber, ["номерзаказ", "заказ", "номерчек", "чек", "order", "invoice", "номер", "тапсырыс"]),
        (SalesField.Channel, ["канал", "источник", "площадка", "channel", "source", "арна"]),
        (SalesField.Variant, ["вариант", "вариация", "модификац", "размер", "цвет", "variant", "size", "color"]),
        (SalesField.Quantity, ["количество", "колво", "qty", "quantity", "саны"]),
        (SalesField.Amount, ["сумма", "итого", "выручка", "стоимость", "оплачено", "amount", "total", "sum", "revenue", "сомасы"]),
        (SalesField.UnitPrice, ["цена", "price", "баға"]),
        (SalesField.Product, ["товар", "наименование", "название", "продукт", "позиция", "услуга", "product", "item", "name", "тауар", "атауы"]),
    ];

    private static readonly string[] ServicePrefixes =
        ["артикул", "код", "штрихкод", "баркод", "sku", "barcode", "code", "категор", "группа", "бренд", "brand", "category", "едизм", "единица", "оплата", "способ", "доставка", "адрес", "город", "комментарий"];

    private static readonly string[] CancelledWords = ["отмен", "возврат", "вернул", "неоплач", "cancel", "refund", "return", "rejected"];

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK",
        "dd.MM.yyyy", "d.M.yyyy", "dd.MM.yyyy HH:mm", "dd.MM.yyyy H:mm", "dd.MM.yyyy HH:mm:ss", "d.M.yyyy H:mm", "dd.MM.yy",
        "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm", "dd-MM-yyyy", "yyyy.MM.dd",
    ];

    public static SalesField? MatchHeader(string header)
    {
        var normalized = CatalogParser.NormalizeHeader(header);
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

    /// <summary>
    /// Разбирает таблицу. Нет нужных столбцов или слишком много строк — <see cref="CatalogFileException"/>.
    /// Даты позже завтрашнего дня относительно today считаются ошибкой.
    /// </summary>
    public static SalesParseResult Parse(IReadOnlyList<string[]> table, DateOnly today, SalesParseOptions? options = null)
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
            throw new CatalogFileException("Файл пустой. Первая строка — заголовки столбцов, дальше по продаже в строке");
        }

        var header = table[headerIndex];
        var columns = options?.Mapping is { } mapping ? ApplyMapping(header, mapping) : MatchColumns(header);
        var used = columns.Values.ToHashSet();
        var ignored = header
            .Select((h, c) => (Title: h.Trim(), Index: c))
            .Where(h => h.Title.Length > 0 && !used.Contains(h.Index))
            .Select(h => h.Title)
            .ToList();

        var missing = MissingRequired(columns.Keys);
        if (missing.Count > 0)
        {
            var found = string.Join(", ", header.Where(h => h.Trim().Length > 0).Select(h => $"«{h.Trim()}»"));
            throw new CatalogFileException(
                $"Не найдены обязательные столбцы: {string.Join(", ", missing)}. В первой строке файла: {(found.Length > 0 ? found : "пусто")}. Скачайте пример и сверьте заголовки");
        }

        var dataRows = table.Count - headerIndex - 1;
        if (dataRows > MaxRows)
        {
            throw new CatalogFileException($"В файле {dataRows} строк, за один раз можно загрузить до {MaxRows}. Разбейте файл по месяцам");
        }

        var maxDate = today.AddDays(1);
        var rows = new List<ParsedSale>();
        var errors = new List<CatalogRowError>();
        var cancelled = new List<int>();
        var excluded = new List<int>();
        var errorValues = new Dictionary<int, IReadOnlyDictionary<SalesField, string>>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = headerIndex + 1; i < table.Count; i++)
        {
            var cells = table[i];
            if (IsEmpty(cells))
            {
                continue;
            }

            var rowNumber = i + 1;
            if (options?.Excluded?.Contains(rowNumber) == true)
            {
                excluded.Add(rowNumber);
                continue;
            }

            var fixes = options?.Fixes?.GetValueOrDefault(rowNumber);
            string? Cell(SalesField field)
            {
                if (!columns.TryGetValue(field, out var index))
                {
                    return null;
                }

                if (fixes is not null && fixes.TryGetValue(field, out var fixedValue))
                {
                    return fixedValue.Trim();
                }

                return index < cells.Length ? cells[index].Trim() : string.Empty;
            }

            if (Cell(SalesField.Status) is { Length: > 0 } status && IsCancelled(status))
            {
                cancelled.Add(rowNumber);
                continue;
            }

            var sale = ParseRow(Cell, rowNumber, maxDate, out var error);
            if (sale is null)
            {
                errors.Add(new CatalogRowError(rowNumber, error!));
                errorValues[rowNumber] = columns.Keys.ToDictionary(f => f, f => Cell(f) ?? string.Empty);
                continue;
            }

            var key = SaleKey(sale);
            if (seen.TryGetValue(key, out var firstRow))
            {
                errors.Add(new CatalogRowError(rowNumber, $"Повтор строки {firstRow}, строка пропущена"));
                errorValues[rowNumber] = columns.Keys.ToDictionary(f => f, f => Cell(f) ?? string.Empty);
                continue;
            }

            seen[key] = rowNumber;
            rows.Add(sale);
        }

        return new SalesParseResult(columns.ToDictionary(c => c.Key, c => header[c.Value].Trim()), ignored, rows, errors, cancelled)
        {
            Headers = header.Select(h => h.Trim()).Where(h => h.Length > 0).ToList(),
            ErrorRowValues = errorValues,
            ExcludedRows = excluded,
        };
    }

    /// <summary>Заголовки файла: первая непустая строка. Пустой файл — <see cref="CatalogFileException"/>.</summary>
    public static IReadOnlyList<string> Headers(IReadOnlyList<string[]> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var header = table.FirstOrDefault(r => !IsEmpty(r))
            ?? throw new CatalogFileException("Файл пустой. Первая строка — заголовки столбцов, дальше по продаже в строке");
        return header.Select(h => h.Trim()).Where(h => h.Length > 0).ToList();
    }

    /// <summary>Каких обязательных полей нет в сопоставлении: дата, товар, сумма или цена.</summary>
    public static IReadOnlyList<string> MissingRequired(IReadOnlyCollection<SalesField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var missing = new List<string>();
        if (!fields.Contains(SalesField.Date))
        {
            missing.Add("«Дата»");
        }

        if (!fields.Contains(SalesField.Product))
        {
            missing.Add("«Товар»");
        }

        if (!fields.Contains(SalesField.Amount) && !fields.Contains(SalesField.UnitPrice))
        {
            missing.Add("«Сумма» или «Цена»");
        }

        return missing;
    }

    /// <summary>Предложение сопоставления (FR-502): столбцы узнаются по названию, первый подходящий на поле.</summary>
    public static IReadOnlyDictionary<SalesField, string> ProposeMapping(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var proposal = new Dictionary<SalesField, string>();
        foreach (var title in headers)
        {
            if (MatchHeader(title) is { } field && !proposal.ContainsKey(field))
            {
                proposal[field] = title;
            }
        }

        return proposal;
    }

    private static Dictionary<SalesField, int> MatchColumns(string[] header)
    {
        var columns = new Dictionary<SalesField, int>();
        for (var c = 0; c < header.Length; c++)
        {
            var title = header[c].Trim();
            if (title.Length > 0 && MatchHeader(title) is { } field && !columns.ContainsKey(field))
            {
                columns[field] = c;
            }
        }

        return columns;
    }

    /// <summary>Сопоставление, подтверждённое человеком: поле → заголовок столбца как в файле.</summary>
    private static Dictionary<SalesField, int> ApplyMapping(string[] header, IReadOnlyDictionary<SalesField, string> mapping)
    {
        var columns = new Dictionary<SalesField, int>();
        foreach (var (field, title) in mapping)
        {
            var index = Array.FindIndex(header, h => string.Equals(h.Trim(), title.Trim(), StringComparison.Ordinal));
            if (index < 0)
            {
                throw new CatalogFileException($"Столбца «{title}» нет в первой строке файла. Выберите столбец заново");
            }

            if (columns.ContainsValue(index))
            {
                throw new CatalogFileException($"Столбец «{title}» выбран для двух полей. Одному столбцу — одно поле");
            }

            columns[field] = index;
        }

        return columns;
    }

    /// <summary>Ключ продажи для поиска повторов в файле и между загрузками.</summary>
    public static string SaleKey(ParsedSale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        return SaleKey(sale.SoldOn, sale.OrderNumber, sale.Customer, sale.ProductName, sale.Variant, sale.Quantity, sale.Amount);
    }

    public static string SaleKey(DateOnly soldOn, string? orderNumber, string? customer, string productName, string? variant, decimal quantity, long amount) =>
        string.Join(
            '\u001f',
            soldOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            (orderNumber ?? string.Empty).ToLowerInvariant(),
            CustomerKey(customer) ?? string.Empty,
            CatalogParser.ProductKey(productName, variant),
            quantity.ToString("0.###", CultureInfo.InvariantCulture),
            amount.ToString(CultureInfo.InvariantCulture));

    /// <summary>Клиент для повторных покупок: 10 последних цифр телефона (+7 и 8 — один номер) или имя строчными.</summary>
    public static string? CustomerKey(string? customer)
    {
        if (string.IsNullOrWhiteSpace(customer))
        {
            return null;
        }

        var digits = new string(customer.Where(char.IsDigit).ToArray());
        if (digits.Length >= 10 && digits.Length * 2 >= customer.Count(c => !char.IsWhiteSpace(c)))
        {
            return "tel:" + digits[^10..];
        }

        return string.Join(' ', customer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }

    public static bool TryParseDate(string text, out DateOnly date)
    {
        date = default;
        var value = text.Trim();
        if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
        {
            date = DateOnly.FromDateTime(parsed);
            return true;
        }

        // Дата как число Excel (порядковый номер дня), если ячейка не была отформатирована датой
        if (double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var serial) && serial is > 30000 and < 80000)
        {
            date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
            return true;
        }

        return false;
    }

    public static bool TryParseQuantity(string text, out decimal quantity)
    {
        var cleaned = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch) || ch is '.' or '-')
            {
                cleaned.Append(ch);
            }
            else if (ch == ',')
            {
                cleaned.Append('.');
            }
            else if (!char.IsWhiteSpace(ch) && !char.IsLetter(ch))
            {
                quantity = 0;
                return false;
            }
        }

        return decimal.TryParse(cleaned.ToString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out quantity);
    }

    private static ParsedSale? ParseRow(Func<SalesField, string?> cell, int rowNumber, DateOnly maxDate, out string? error)
    {
        error = null;
        var dateText = cell(SalesField.Date)!;
        if (dateText.Length == 0)
        {
            error = "Не указана дата";
            return null;
        }

        if (!TryParseDate(dateText, out var soldOn))
        {
            error = $"Дата «{dateText}» не распознана — нужен формат 25.11.2026 или 2026-11-25";
            return null;
        }

        if (soldOn < MinDate || soldOn > maxDate)
        {
            error = $"Дата {soldOn:dd.MM.yyyy} вне допустимого периода";
            return null;
        }

        var product = Collapse(cell(SalesField.Product)!);
        if (product.Length == 0)
        {
            error = "Не указан товар";
            return null;
        }

        if (product.Length > CatalogParser.MaxNameLength)
        {
            error = $"Название товара длиннее {CatalogParser.MaxNameLength} символов";
            return null;
        }

        var quantity = 1m;
        if (cell(SalesField.Quantity) is { Length: > 0 } quantityText)
        {
            if (!TryParseQuantity(quantityText, out quantity) || quantity <= 0)
            {
                error = $"«{product}»: количество «{quantityText}» — не число больше нуля";
                return null;
            }
        }

        long amount;
        if (cell(SalesField.Amount) is { Length: > 0 } amountText)
        {
            if (!CatalogParser.TryParseMoney(amountText, out amount))
            {
                error = $"«{product}»: сумма «{amountText}» — не число";
                return null;
            }
        }
        else if (cell(SalesField.UnitPrice) is { Length: > 0 } priceText)
        {
            if (!CatalogParser.TryParseMoney(priceText, out var price))
            {
                error = $"«{product}»: цена «{priceText}» — не число";
                return null;
            }

            amount = (long)Math.Round(price * quantity, MidpointRounding.AwayFromZero);
        }
        else
        {
            error = $"«{product}»: не указана сумма";
            return null;
        }

        if (amount < 0)
        {
            error = $"«{product}»: отрицательная сумма — возвраты пока не учитываются";
            return null;
        }

        long? cost = null;
        if (cell(SalesField.Cost) is { Length: > 0 } costText)
        {
            if (!CatalogParser.TryParseMoney(costText, out var parsedCost) || parsedCost < 0)
            {
                error = $"«{product}»: себестоимость «{costText}» — не число или меньше нуля";
                return null;
            }

            cost = parsedCost;
        }

        return new ParsedSale(
            rowNumber,
            soldOn,
            Limit(cell(SalesField.OrderNumber), 100),
            Limit(cell(SalesField.Customer), 200),
            product,
            Limit(cell(SalesField.Variant) is { } v ? Collapse(v) : null, 200),
            quantity,
            amount,
            cost,
            Limit(cell(SalesField.Channel) is { } ch ? Collapse(ch) : null, 100));
    }

    private static bool IsCancelled(string status)
    {
        var normalized = CatalogParser.NormalizeHeader(status);
        return CancelledWords.Any(w => normalized.Contains(w, StringComparison.Ordinal));
    }

    private static string? Limit(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length > max ? value[..max] : value;

    private static bool IsEmpty(string[] cells) => cells.All(string.IsNullOrWhiteSpace);

    private static string Collapse(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
