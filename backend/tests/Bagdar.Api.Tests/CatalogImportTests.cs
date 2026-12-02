using System.Text;
using Bagdar.Api.Products;

namespace Bagdar.Api.Tests;

/// <summary>Импорт каталога из CSV/Excel (FR-103): заголовки, суммы, наличие, ошибки по строкам, пример.</summary>
public class CatalogImportTests
{
    [Theory]
    [InlineData("Название", CatalogField.Name)]
    [InlineData("Наименование товара", CatalogField.Name)]
    [InlineData("Цена, ₸", CatalogField.Price)]
    [InlineData("Цена продажи (тг)", CatalogField.Price)]
    [InlineData("Цена закупки", CatalogField.DirectCost)]
    [InlineData("Закупочная цена, KZT", CatalogField.DirectCost)]
    [InlineData("Себестоимость", CatalogField.DirectCost)]
    [InlineData("Остаток, шт", CatalogField.InStock)]
    [InlineData("В наличии", CatalogField.InStock)]
    [InlineData("Размер", CatalogField.Variant)]
    [InlineData("Описание", CatalogField.Description)]
    [InlineData("Price", CatalogField.Price)]
    public void RecognisesHeaders(string header, CatalogField expected)
    {
        Assert.Equal(expected, CatalogParser.MatchHeader(header));
    }

    [Theory]
    [InlineData("Артикул")]
    [InlineData("Товарная группа")]
    [InlineData("Штрихкод")]
    [InlineData("ID")]
    [InlineData("Что-то своё")]
    public void ServiceAndUnknownHeadersAreIgnored(string header)
    {
        Assert.Null(CatalogParser.MatchHeader(header));
    }

    [Theory]
    [InlineData("18900", 18900)]
    [InlineData("18 900", 18900)]
    [InlineData("18 900 ₸", 18900)]
    [InlineData("18 900 тг", 18900)]
    [InlineData("1,500", 1500)]
    [InlineData("1.250.000", 1250000)]
    [InlineData("12500,50", 12501)]
    [InlineData("12 500.49", 12500)]
    [InlineData("1 234,56", 1235)]
    [InlineData("0", 0)]
    public void ParsesMoney(string text, long expected)
    {
        Assert.True(CatalogParser.TryParseMoney(text, out var tenge));
        Assert.Equal(expected, tenge);
    }

    [Theory]
    [InlineData("")]
    [InlineData("дорого")]
    [InlineData("12-5")]
    public void RejectsBadMoney(string text)
    {
        Assert.False(CatalogParser.TryParseMoney(text, out _));
    }

    [Theory]
    [InlineData("да", true)]
    [InlineData("Есть", true)]
    [InlineData("В наличии", true)]
    [InlineData("нет", false)]
    [InlineData("Нет в наличии", false)]
    [InlineData("12", true)]
    [InlineData("0", false)]
    [InlineData("5 шт", true)]
    public void ParsesStock(string text, bool expected)
    {
        Assert.True(CatalogParser.TryParseStock(text, out var inStock));
        Assert.Equal(expected, inStock);
    }

    [Fact]
    public void ParsesRowsAndReportsErrorsWithExcelRowNumbers()
    {
        var table = Table(
            ["Артикул", "Наименование", "Размер", "Цена, ₸", "Закупочная цена", "Остаток"],
            ["A1", "Худи", "M", "18 900", "8 200", "4"],
            ["", "", "", "", "", ""],
            ["A2", "Футболка", "S", "", "2100", "да"],
            ["A3", "Джинсы", "32", "24000", "", "0"],
            ["A4", "худи", "m", "19 000", "8 000", "1"],
            ["A5", "Шапка", "", "5000", "1000", "может быть"]);

        var result = CatalogParser.Parse(table);

        Assert.Equal(["Артикул"], result.IgnoredColumns);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(new CatalogRow(2, "Худи", "M", 18900, 8200, true, null), result.Rows[0]);
        Assert.Equal(new CatalogRow(5, "Джинсы", "32", 24000, 0, false, null), result.Rows[1]);
        Assert.Collection(
            result.Errors,
            e => Assert.Equal((4, "«Футболка»: не указана цена"), (e.RowNumber, e.Message)),
            e => Assert.Equal((6, "Повтор товара из строки 2, строка пропущена"), (e.RowNumber, e.Message)),
            e => Assert.Equal(7, e.RowNumber));
    }

    [Fact]
    public void MissingOptionalColumnsLeaveFieldsUntouched()
    {
        var result = CatalogParser.Parse(Table(["Товар", "Цена"], ["Кофе", "1200"]));

        Assert.Equal(new CatalogRow(2, "Кофе", null, 1200, null, null, null), Assert.Single(result.Rows));
    }

    [Fact]
    public void RequiresNameAndPriceColumns()
    {
        var error = Assert.Throws<CatalogFileException>(() => CatalogParser.Parse(Table(["Товар", "Количество"], ["Кофе", "3"])));

        Assert.Contains("«Товар», «Количество»", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CsvWithSemicolonsQuotesAndWindows1251()
    {
        const string csv = "Название;Цена;Описание\r\n\"Худи \"\"Base\"\"\";18 900;\"Хлопок; флис\nвнутри\"\r\nКофе;1200;\r\n";
        var bytes = Encoding.GetEncoding(1251).GetBytes(csv);

        var table = CatalogFileReader.Read(new MemoryStream(bytes), "каталог.csv");

        Assert.Equal(3, table.Count);
        Assert.Equal(["Худи \"Base\"", "18 900", "Хлопок; флис\nвнутри"], table[1]);
        Assert.Equal(["Кофе", "1200", ""], table[2]);
    }

    [Fact]
    public void CsvWithCommasAndBom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("name,price\n\"Coffee, large\",1500\n")).ToArray();

        var table = CatalogFileReader.Read(new MemoryStream(bytes), "catalog.CSV");

        Assert.Equal(["name", "price"], table[0]);
        Assert.Equal(["Coffee, large", "1500"], table[1]);
    }

    [Fact]
    public void OldXlsIsRejectedWithHint()
    {
        var error = Assert.Throws<CatalogFileException>(() => CatalogFileReader.Read(new MemoryStream([1, 2, 3]), "old.xls"));

        Assert.Contains(".xlsx", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TemplatesHaveAllColumnsAndOnlyAPlaceholderRow()
    {
        foreach (var (bytes, name) in new[] { (CatalogTemplate.BuildXlsx(), "primer.xlsx"), (CatalogTemplate.BuildCsv(), "primer.csv") })
        {
            var result = CatalogParser.Parse(CatalogFileReader.Read(new MemoryStream(bytes), name));

            // Все шесть столбцов узнаются, строка-пример не превращается в товар
            Assert.Equal(6, result.Columns.Count);
            Assert.Empty(result.IgnoredColumns);
            Assert.Empty(result.Rows);
            Assert.Equal((2, "Это строка-пример из шаблона — замените её своим товаром"), (Assert.Single(result.Errors).RowNumber, result.Errors[0].Message));
        }
    }

    [Fact]
    public void FilledTemplateRowIsImported()
    {
        var result = CatalogParser.Parse(Table(
            ["Название", "Вариант", "Цена, ₸", "Себестоимость, ₸", "В наличии", "Описание"],
            ["Худи", "Чёрный, M", "18 900", "8 200", "да", "Хлопок"]));

        Assert.Equal(new CatalogRow(2, "Худи", "Чёрный, M", 18900, 8200, true, "Хлопок"), Assert.Single(result.Rows));
    }

    private static List<string[]> Table(params string[][] rows) => [.. rows];
}
