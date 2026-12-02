using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace Bagdar.Api.Products;

/// <summary>Файл-пример для импорта каталога (FR-103): заголовки, несколько товаров и подсказки по заполнению.</summary>
public static class CatalogTemplate
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string CsvContentType = "text/csv; charset=utf-8";

    private static readonly string[] Headers = ["Название", "Вариант", "Цена, ₸", "Себестоимость, ₸", "В наличии", "Описание"];

    /// <summary>Название в строке-примере. Если строку не заменили, импорт её пропускает.</summary>
    public const string PlaceholderName = "Название товара";

    // Одна строка-пример: показывает, что писать в каждом столбце
    private static readonly (string Name, string Variant, long Price, long Cost, string InStock, string Description)[] Samples =
    [
        (PlaceholderName, "Размер, цвет или объём", 0, 0, "да", "Короткое описание товара"),
    ];

    private static readonly string[] Hints =
    [
        "Одна строка — один товар или услуга. Первая строка — заголовки, их не удаляйте.",
        "Вторая строка — пример. Замените её своим товаром и добавьте остальные ниже.",
        "Обязательные столбцы: «Название» и «Цена». Остальные можно не заполнять или удалить.",
        "Вариант — размер, цвет или объём. Одинаковое название с разными вариантами — разные товары.",
        "Цена и себестоимость — в тенге, можно с пробелами: 18 900. Себестоимость — сколько товар стоит вам. Маржа посчитается сама.",
        "В наличии: да или нет, либо остаток числом (0 — нет в наличии).",
        "Порядок столбцов любой. Подойдут и заголовки из выгрузки Kaspi, 1С или МойСклад: «Наименование», «Закупочная цена», «Остаток».",
        "Если товар с таким названием и вариантом уже есть, он обновится. Товары, которых нет в файле, не удаляются.",
    ];

    public static byte[] BuildXlsx()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Товары");
        for (var c = 0; c < Headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = Headers[c];
        }

        var header = sheet.Range(1, 1, 1, Headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F4F2");

        for (var r = 0; r < Samples.Length; r++)
        {
            var (name, variant, price, cost, inStock, description) = Samples[r];
            var row = r + 2;
            sheet.Cell(row, 1).Value = name;
            sheet.Cell(row, 2).Value = variant;
            sheet.Cell(row, 3).Value = price;
            sheet.Cell(row, 4).Value = cost;
            sheet.Cell(row, 5).Value = inStock;
            sheet.Cell(row, 6).Value = description;
        }

        sheet.Range(2, 3, Samples.Length + 1, 4).Style.NumberFormat.Format = "# ##0";
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();

        var hints = workbook.AddWorksheet("Как заполнить");
        hints.Cell(1, 1).Value = "Как заполнить каталог";
        hints.Cell(1, 1).Style.Font.Bold = true;
        for (var i = 0; i < Hints.Length; i++)
        {
            hints.Cell(i + 3, 1).Value = $"{i + 1}. {Hints[i]}";
        }

        hints.Column(1).Width = 120;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>CSV через точку с запятой в UTF-8 с BOM — так его правильно открывает русский Excel.</summary>
    public static byte[] BuildCsv()
    {
        var text = new StringBuilder();
        text.AppendJoin(';', Headers.Select(Quote)).Append("\r\n");
        foreach (var (name, variant, price, cost, inStock, description) in Samples)
        {
            text.AppendJoin(';', new[] { name, variant, price.ToString(CultureInfo.InvariantCulture), cost.ToString(CultureInfo.InvariantCulture), inStock, description }.Select(Quote)).Append("\r\n");
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Quote(string value) =>
        value.IndexOfAny([';', '"', '\n', '\r', ',']) >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
}
