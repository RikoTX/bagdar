using Bagdar.Api.Products;
using Bagdar.Api.Sales;

namespace Bagdar.Api.Tests;

/// <summary>Загрузка продаж (FR-501, FR-503) и сводка (FR-505).</summary>
public class SalesImportTests
{
    private static readonly DateOnly Today = new(2026, 12, 2);

    [Theory]
    [InlineData("Дата", SalesField.Date)]
    [InlineData("Дата заказа", SalesField.Date)]
    [InlineData("Номер заказа", SalesField.OrderNumber)]
    [InlineData("№ заказа", SalesField.OrderNumber)]
    [InlineData("Номер телефона", SalesField.Customer)]
    [InlineData("Клиент", SalesField.Customer)]
    [InlineData("Наименование товара", SalesField.Product)]
    [InlineData("Кол-во", SalesField.Quantity)]
    [InlineData("Сумма заказа, ₸", SalesField.Amount)]
    [InlineData("Деньги", SalesField.Amount)]
    [InlineData("День продажи", SalesField.Date)]
    [InlineData("Цена за единицу", SalesField.UnitPrice)]
    [InlineData("Цена закупки", SalesField.Cost)]
    [InlineData("Канал продаж", SalesField.Channel)]
    [InlineData("Статус", SalesField.Status)]
    public void RecognisesHeaders(string header, SalesField expected)
    {
        Assert.Equal(expected, SalesParser.MatchHeader(header));
    }

    [Theory]
    [InlineData("Способ оплаты")]
    [InlineData("Адрес доставки")]
    [InlineData("Артикул")]
    public void ServiceHeadersAreIgnored(string header)
    {
        Assert.Null(SalesParser.MatchHeader(header));
    }

    [Theory]
    [InlineData("25.11.2026", 2026, 11, 25)]
    [InlineData("25.11.2026 14:30", 2026, 11, 25)]
    [InlineData("2026-11-25", 2026, 11, 25)]
    [InlineData("2026-11-25 09:05", 2026, 11, 25)]
    [InlineData("5.1.2026", 2026, 1, 5)]
    [InlineData("46351", 2026, 11, 25)]
    public void ParsesDates(string text, int year, int month, int day)
    {
        Assert.True(SalesParser.TryParseDate(text, out var date));
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData("+7 701 234 56 78", "tel:7012345678")]
    [InlineData("87012345678", "tel:7012345678")]
    [InlineData("  Айгерим  Н. ", "айгерим н.")]
    public void NormalisesCustomers(string customer, string expected)
    {
        Assert.Equal(expected, SalesParser.CustomerKey(customer));
    }

    [Fact]
    public void ParsesRowsAndReportsProblemsWithRowNumbers()
    {
        var table = Table(
            ["Дата", "№ заказа", "Телефон", "Товар", "Кол-во", "Цена", "Статус", "Способ оплаты"],
            ["25.11.2026", "1001", "+7 701 111 22 33", "Латте", "2", "1 800", "Оплачен", "Kaspi Gold"],
            ["25.11.2026", "1002", "", "Круассан", "1", "1200", "Отменён", ""],
            ["32.11.2026", "1003", "", "Латте", "1", "1800", "Оплачен", ""],
            ["25.11.2026", "1004", "", "", "1", "1800", "Оплачен", ""],
            ["25.11.2026", "1005", "", "Латте", "0", "1800", "Оплачен", ""],
            ["25.11.2026", "1006", "", "Латте", "1", "-1800", "Оплачен", ""],
            ["10.12.2026", "1007", "", "Латте", "1", "1800", "Оплачен", ""],
            ["25.11.2026", "1001", "+7 701 111 22 33", "Латте", "2", "1 800", "Оплачен", ""]);

        var result = SalesParser.Parse(table, Today);

        Assert.Equal(["Способ оплаты"], result.IgnoredColumns);
        var sale = Assert.Single(result.Rows);
        Assert.Equal(new ParsedSale(2, new DateOnly(2026, 11, 25), "1001", "+7 701 111 22 33", "Латте", null, 2, 3600, null, null), sale);
        // Отмена — не ошибка данных: отдельный список
        Assert.Equal([3], result.CancelledRows);
        Assert.Equal([4, 5, 6, 7, 8, 9], result.Errors.Select(e => e.RowNumber));
        Assert.Contains("не распознана", result.Errors[0].Message, StringComparison.Ordinal);
        Assert.Equal("Не указан товар", result.Errors[1].Message);
        Assert.Contains("количество", result.Errors[2].Message, StringComparison.Ordinal);
        Assert.Contains("отрицательная", result.Errors[3].Message, StringComparison.Ordinal);
        Assert.Contains("вне допустимого периода", result.Errors[4].Message, StringComparison.Ordinal);
        Assert.Equal("Повтор строки 2, строка пропущена", result.Errors[5].Message);
    }

    [Fact]
    public void RequiresDateProductAndAmountColumns()
    {
        var error = Assert.Throws<CatalogFileException>(() => SalesParser.Parse(Table(["Товар", "Количество"], ["Латте", "1"]), Today));

        Assert.Contains("«Дата»", error.Message, StringComparison.Ordinal);
        Assert.Contains("«Сумма» или «Цена»", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TemplatesHaveAllColumnsAndOnlyAPlaceholderRow()
    {
        foreach (var (bytes, name) in new[] { (SalesTemplate.BuildXlsx(), "primer.xlsx"), (SalesTemplate.BuildCsv(), "primer.csv") })
        {
            var result = SalesParser.Parse(CatalogFileReader.Read(new MemoryStream(bytes), name), Today);

            Assert.Equal(8, result.Columns.Count);
            Assert.Empty(result.IgnoredColumns);
            var row = Assert.Single(result.Rows);
            Assert.Equal(SalesTemplate.PlaceholderProduct, row.ProductName);
            Assert.Equal(new DateOnly(2026, 11, 25), row.SoldOn);
        }
    }

    [Fact]
    public void SummaryComparesWithPreviousPeriod()
    {
        // 7 дней: 26.11–02.12, прошлый период: 19.11–25.11
        SaleFact[] sales =
        [
            Fact(2026, 11, 20, "o1", "anna", "Латте", 2000, 600, "Kaspi"),
            Fact(2026, 11, 21, "o2", "bob", "Торт", 10000, 6000, "Instagram"),
            Fact(2026, 11, 27, "o3", "anna", "Латте", 3000, 900, "Kaspi"),
            Fact(2026, 11, 27, "o3", "anna", "Круассан", 1000, null, "Kaspi"),
            Fact(2026, 12, 2, "o4", "dina", "Латте", 2000, 600, null),
        ];

        var summary = SalesSummaryCalculator.Build(sales, 7);

        Assert.True(summary.HasData);
        Assert.Equal(new DateOnly(2026, 11, 26), summary.Period!.Start);
        Assert.Equal(new DateOnly(2026, 11, 25), summary.PreviousPeriod!.End);
        var kpi = summary.Kpis.ToDictionary(k => k.Id);
        Assert.Equal(6000m, kpi["revenue"].Current.Value);
        Assert.Equal(12000m, kpi["revenue"].Previous.Value);
        Assert.Equal(-50m, kpi["revenue"].Change.Value);
        Assert.Equal(2m, kpi["orders"].Current.Value);
        Assert.Equal(3000m, kpi["average_check"].Current.Value);
        // Прибыль только по строкам с себестоимостью: (3000 + 2000) − (900 + 600)
        Assert.Equal(3500m, kpi["gross_profit"].Current.Value);
        Assert.Single(kpi["gross_profit"].Current.Warnings);
        Assert.Equal(0.7m, kpi["gross_margin"].Current.Value);
        // anna покупала до периода — повторная, dina — новая
        Assert.Equal(0.5m, kpi["repeat_share"].Current.Value);

        Assert.Equal("Латте", summary.TopProducts[0].Name);
        Assert.Equal(5000, summary.TopProducts[0].Revenue);
        Assert.Equal(150m, summary.TopProducts[0].ChangePercent);
        var declining = Assert.Single(summary.DecliningProducts);
        Assert.Equal(("Торт", 0L, 10000L, -100m), (declining.Name, declining.Revenue, declining.PreviousRevenue, declining.ChangePercent!.Value));
        Assert.Equal(["Kaspi", "Не указан"], summary.Channels.Select(c => c.Channel));
        Assert.Equal(66.7m, summary.Channels[0].SharePercent);
        Assert.Equal(7, summary.Daily.Count);
    }

    [Fact]
    public void EmptySummaryWithoutSales()
    {
        var summary = SalesSummaryCalculator.Build([], 30);

        Assert.False(summary.HasData);
        Assert.Empty(summary.Kpis);
    }

    [Fact]
    public void NoPreviousSalesGivesLabelInsteadOfChange()
    {
        var summary = SalesSummaryCalculator.Build([Fact(2026, 12, 1, "o1", null, "Латте", 2000, 600, null)], 30);

        var revenue = summary.Kpis.Single(k => k.Id == "revenue");
        Assert.Null(revenue.Change.Value);
        Assert.Equal("нет данных за прошлый период", revenue.Change.EmptyLabel);
        Assert.DoesNotContain(summary.Kpis, k => k.Id == "repeat_share");
    }

    [Fact]
    public void ProposesMappingForRecognisedHeadersOnly()
    {
        var proposal = SalesParser.ProposeMapping(["Когда", "Дата", "Позиция", "Итого", "Артикул"]);

        Assert.Equal("Дата", proposal[SalesField.Date]);
        Assert.Equal("Позиция", proposal[SalesField.Product]);
        Assert.Equal("Итого", proposal[SalesField.Amount]);
        Assert.Equal(3, proposal.Count);
        Assert.Empty(SalesParser.MissingRequired(proposal.Keys.ToList()));
        Assert.Equal(["«Дата»"], SalesParser.MissingRequired([SalesField.Product, SalesField.Amount]));
    }

    [Fact]
    public void ConfirmedMappingUsesChosenColumnsInsteadOfNames()
    {
        // FR-502: человек решил, что «Когда» — дата, а «Позиция» — товар; столбец «Дата» здесь — дата доставки
        var table = Table(
            ["Когда", "Дата", "Позиция", "Деньги"],
            ["25.11.2026", "30.11.2026", "Латте", "1500"]);
        var mapping = new Dictionary<SalesField, string>
        {
            [SalesField.Date] = "Когда",
            [SalesField.Product] = "Позиция",
            [SalesField.Amount] = "Деньги",
        };

        var result = SalesParser.Parse(table, Today, new SalesParseOptions(mapping, null, null));

        var sale = Assert.Single(result.Rows);
        Assert.Equal(new DateOnly(2026, 11, 25), sale.SoldOn);
        Assert.Equal(1500, sale.Amount);
        Assert.Equal(["Дата"], result.IgnoredColumns);
        Assert.Equal(["Когда", "Дата", "Позиция", "Деньги"], result.Headers);
    }

    [Fact]
    public void MappingToMissingColumnOrOneColumnTwiceFails()
    {
        var table = Table(["Дата", "Товар", "Сумма"], ["25.11.2026", "Латте", "1500"]);

        Assert.Throws<CatalogFileException>(() => SalesParser.Parse(table, Today, new SalesParseOptions(
            new Dictionary<SalesField, string> { [SalesField.Date] = "Дата", [SalesField.Product] = "Нет такого", [SalesField.Amount] = "Сумма" }, null, null)));
        Assert.Throws<CatalogFileException>(() => SalesParser.Parse(table, Today, new SalesParseOptions(
            new Dictionary<SalesField, string> { [SalesField.Date] = "Дата", [SalesField.Product] = "Товар", [SalesField.Amount] = "Товар" }, null, null)));
    }

    [Fact]
    public void FixesRepairErrorRowsAndExcludedRowsAreSkipped()
    {
        // FR-504: строка 2 с нечисловой суммой исправлена, строка 3 исключена человеком
        var table = Table(
            ["Дата", "Товар", "Сумма"],
            ["25.11.2026", "Латте", "полторы тысячи"],
            ["25.11.2026", "Капучино", "-100"],
            ["26.11.2026", "Раф", "2000"]);

        var before = SalesParser.Parse(table, Today);
        Assert.Equal([2, 3], before.Errors.Select(e => e.RowNumber));
        Assert.Equal("полторы тысячи", before.ErrorRowValues[2][SalesField.Amount]);

        var fixes = new Dictionary<int, IReadOnlyDictionary<SalesField, string>> { [2] = new Dictionary<SalesField, string> { [SalesField.Amount] = "1500" } };
        var after = SalesParser.Parse(table, Today, new SalesParseOptions(null, fixes, new HashSet<int> { 3 }));

        Assert.Empty(after.Errors);
        Assert.Equal([3], after.ExcludedRows);
        Assert.Equal([1500L, 2000L], after.Rows.Select(r => r.Amount));
    }

    private static SaleFact Fact(int y, int m, int d, string order, string? customer, string product, long amount, long? cost, string? channel) =>
        new(new DateOnly(y, m, d), order, customer, product, null, 1, amount, cost, channel);

    private static List<string[]> Table(params string[][] rows) => [.. rows];
}
