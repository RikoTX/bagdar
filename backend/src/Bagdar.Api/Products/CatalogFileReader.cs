using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace Bagdar.Api.Products;

/// <summary>Файл не удалось прочитать как таблицу: неподдерживаемый формат или повреждённый файл.</summary>
public sealed class CatalogFileException(string message) : Exception(message);

/// <summary>
/// Читает таблицу каталога из .xlsx или .csv в строки ячеек. Первая непустая строка — заголовки.
/// CSV: разделитель ; , или табуляция определяется по строке заголовков, кодировка UTF-8 или Windows-1251
/// (так сохраняет русский Excel).
/// </summary>
public static class CatalogFileReader
{
    static CatalogFileReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static IReadOnlyList<string[]> Read(Stream content, string fileName)
    {
        ArgumentNullException.ThrowIfNull(content);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".xlsx" => ReadXlsx(content),
            ".csv" or ".txt" => ReadCsv(content),
            ".xls" => throw new CatalogFileException("Старый формат .xls не поддерживается. Откройте файл в Excel и сохраните как .xlsx или .csv"),
            _ => throw new CatalogFileException("Нужен файл .xlsx или .csv"),
        };
    }

    private static List<string[]> ReadXlsx(Stream content)
    {
        try
        {
            using var workbook = new XLWorkbook(content);
            var sheet = workbook.Worksheets.First();
            var used = sheet.RangeUsed();
            if (used is null)
            {
                return [];
            }

            var lastColumn = used.LastColumn().ColumnNumber();
            var rows = new List<string[]>();
            foreach (var row in sheet.Rows(1, used.LastRow().RowNumber()))
            {
                var cells = new string[lastColumn];
                for (var c = 1; c <= lastColumn; c++)
                {
                    cells[c - 1] = CellText(row.Cell(c));
                }

                rows.Add(cells);
            }

            return rows;
        }
        catch (Exception e) when (e is not CatalogFileException)
        {
            throw new CatalogFileException("Не удалось прочитать Excel-файл. Проверьте, что это .xlsx и он не повреждён");
        }
    }

    private static string CellText(IXLCell cell)
    {
        var value = cell.Value;
        if (value.IsNumber)
        {
            // Число из ячейки без разделителей тысяч, чтобы его не перепутать с дробью
            return value.GetNumber().ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (value.IsDateTime)
        {
            // Дата из ячейки — в ISO, чтобы не зависеть от формата отображения
            var date = value.GetDateTime();
            return date.TimeOfDay == TimeSpan.Zero
                ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        if (value.IsBoolean)
        {
            return value.GetBoolean() ? "да" : "нет";
        }

        return value.IsBlank ? string.Empty : cell.GetFormattedString().Trim();
    }

    private static List<string[]> ReadCsv(Stream content)
    {
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        var text = Decode(buffer.ToArray());
        var delimiter = DetectDelimiter(text);
        return ParseCsv(text, delimiter);
    }

    /// <summary>UTF-8 (с BOM или без), иначе Windows-1251.</summary>
    internal static string Decode(byte[] bytes)
    {
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes);
            return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1251).GetString(bytes);
        }
    }

    internal static char DetectDelimiter(string text)
    {
        var end = text.IndexOf('\n', StringComparison.Ordinal);
        var header = end < 0 ? text : text[..end];
        char[] candidates = [';', ',', '\t'];
        var counts = candidates.Select(c => CountOutsideQuotes(header, c)).ToArray();
        var best = Array.IndexOf(counts, counts.Max());
        return counts[best] == 0 ? ',' : candidates[best];
    }

    private static int CountOutsideQuotes(string line, char delimiter)
    {
        var count = 0;
        var quoted = false;
        foreach (var ch in line)
        {
            if (ch == '"')
            {
                quoted = !quoted;
            }
            else if (ch == delimiter && !quoted)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>CSV по RFC 4180: кавычки, удвоенные кавычки и переносы строк внутри значения.</summary>
    internal static List<string[]> ParseCsv(string text, char delimiter)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(ch);
                }

                continue;
            }

            if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == delimiter)
            {
                row.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else if (ch == '\n')
            {
                row.Add(cell.ToString().Trim());
                cell.Clear();
                rows.Add([.. row]);
                row.Clear();
            }
            else if (ch != '\r')
            {
                cell.Append(ch);
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString().Trim());
            rows.Add([.. row]);
        }

        return rows;
    }
}
