using System.Text;
using ClosedXML.Excel;

namespace Bagdar.Api.Sales;

/// <summary>Файл-пример для загрузки продаж: заголовки, одна строка-подсказка и правила заполнения.</summary>
public static class SalesTemplate
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string CsvContentType = "text/csv; charset=utf-8";

    /// <summary>Товар в строке-примере. Если строку не заменили, загрузка её пропускает.</summary>
    public const string PlaceholderProduct = "Название товара";

    private static readonly string[] Headers = ["Дата", "Номер заказа", "Клиент", "Товар", "Вариант", "Количество", "Сумма, ₸", "Канал"];

    private static readonly string[] Placeholder = ["25.11.2026", "1001", "+7 700 000 00 00", PlaceholderProduct, "Размер или цвет", "1", "0", "Kaspi"];

    private static readonly string[] Hints =
    [
        "Одна строка — один товар в заказе. Если в заказе три товара — три строки с одним номером заказа.",
        "Вторая строка — пример. Замените её своими продажами.",
        "Обязательные столбцы: «Дата», «Товар» и «Сумма» (или «Цена» — тогда сумма = цена × количество).",
        "Дата: 25.11.2026 или 2026-11-25. Сумма — в тенге за всю позицию, можно с пробелами: 18 900.",
        "Номер заказа нужен для среднего чека: строки с одним номером — один заказ. Без номера заказом считаются покупки клиента за день.",
        "Клиент — телефон или имя. По нему считаются повторные покупки. +7 и 8 в начале номера — один и тот же клиент.",
        "Канал — где купили: Kaspi, Instagram, WhatsApp, офлайн. По нему видно, какой канал приносит деньги.",
        "Себестоимость в файле не нужна: она берётся из каталога товаров по названию и варианту. Можно добавить столбец «Себестоимость», если в каталоге её нет.",
        "Если есть столбец «Статус», отменённые и возвращённые заказы не учитываются.",
        "Подойдут выгрузки заказов из Kaspi, 1С или МойСклад: столбцы узнаются по названию в любом порядке.",
        "Повторная загрузка тех же строк не удвоит продажи: уже загруженные строки пропускаются.",
    ];

    public static byte[] BuildXlsx()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Продажи");
        for (var c = 0; c < Headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = Headers[c];
            sheet.Cell(2, c + 1).Value = Placeholder[c];
        }

        sheet.Cell(2, 1).Value = new DateTime(2026, 11, 25);
        sheet.Cell(2, 1).Style.DateFormat.Format = "dd.MM.yyyy";
        sheet.Cell(2, 6).Value = 1;
        sheet.Cell(2, 7).Value = 0;
        sheet.Cell(2, 7).Style.NumberFormat.Format = "# ##0";

        var header = sheet.Range(1, 1, 1, Headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F4F2");
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();

        var hints = workbook.AddWorksheet("Как заполнить");
        hints.Cell(1, 1).Value = "Как заполнить продажи";
        hints.Cell(1, 1).Style.Font.Bold = true;
        for (var i = 0; i < Hints.Length; i++)
        {
            hints.Cell(i + 3, 1).Value = $"{i + 1}. {Hints[i]}";
        }

        hints.Column(1).Width = 130;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>CSV через точку с запятой в UTF-8 с BOM — так его правильно открывает русский Excel.</summary>
    public static byte[] BuildCsv()
    {
        var text = new StringBuilder();
        text.AppendJoin(';', Headers.Select(Quote)).Append("\r\n");
        text.AppendJoin(';', Placeholder.Select(Quote)).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Quote(string value) =>
        value.IndexOfAny([';', '"', '\n', '\r', ',']) >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
}
