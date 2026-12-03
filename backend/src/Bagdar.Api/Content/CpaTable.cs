using Bagdar.Calc;
using Bagdar.Calc.Formulas;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Content;

namespace Bagdar.Api.Content;

/// <summary>Что известно о публикации для таблицы CPA. Всё уже посчитано из базы, здесь только формулы.</summary>
/// <param name="PostId">Публикация.</param>
/// <param name="Title">Тема публикации.</param>
/// <param name="CodeWord">Кодовое слово.</param>
/// <param name="Format">Формат.</param>
/// <param name="Offer">Оффер.</param>
/// <param name="Segment">Сегмент.</param>
/// <param name="Spend">Расходы, тенге.</param>
/// <param name="Leads">Заявки с кодовым словом.</param>
/// <param name="Sales">Оплаты этих заявок.</param>
/// <param name="Revenue">Выручка по оплатам, тенге.</param>
/// <param name="Views">Просмотры из последнего снимка метрик; null — не вводились.</param>
/// <param name="Margin">Маржа (доля 0–1): товара публикации или средняя по каталогу; null — себестоимость не известна.</param>
/// <param name="MarginSource">Откуда маржа, для объяснения.</param>
/// <param name="MarginIsAverage">Маржа средняя по каталогу, а не товара публикации: показать предупреждение.</param>
/// <param name="ProductProfitPerSale">Прибыль с продажи товара публикации (цена − прямые затраты); null — товар не выбран.</param>
/// <param name="PreviousCycles">Циклы прошлых публикаций, повтором которых эта является, от старого к новому.</param>
public sealed record CpaPostInput(
    Guid PostId,
    string Title,
    string CodeWord,
    PostFormat Format,
    string? Offer,
    string? Segment,
    long Spend,
    int Leads,
    int Sales,
    long Revenue,
    long? Views,
    decimal? Margin,
    string MarginSource,
    bool MarginIsAverage,
    long? ProductProfitPerSale,
    IReadOnlyList<PublicationCycle> PreviousCycles);

/// <summary>Строка таблицы CPA (FR-1203). Каждая цифра — метрика с формулой для клика.</summary>
public sealed record CpaRow(
    Guid? PostId,
    string Title,
    string? CodeWord,
    PostFormat? Format,
    string? Offer,
    string? Segment,
    long Spend,
    int Leads,
    int Sales,
    long Revenue,
    Metric Cpl,
    Metric Cpa,
    Metric Conversion,
    Metric ProfitBeforeMarketing,
    Metric ResultAfterMarketing,
    Metric Romi,
    Metric? ProfitPerSale,
    PublicationDecision? Decision);

/// <summary>Таблица CPA со строкой «Итого» и параметрами правил, по которым предложены решения.</summary>
public sealed record CpaTable(IReadOnlyList<CpaRow> Rows, CpaRow Total, PublicationRuleSettings Settings, IReadOnlyList<string> Warnings);

/// <summary>Расчёт таблицы CPA (6.12, 8.2, 8.3). Только формулы Bagdar.Calc, без базы.</summary>
public static class CpaCalculator
{
    public const string NoProfitPerSaleReason =
        "Прибыль с продажи не известна: выберите товар в карточке или укажите прямые затраты в каталоге";

    public const string CampaignsTitle = "Кампании без публикации";

    /// <summary>Построить таблицу. campaignSpend — расходы, не привязанные к публикации: попадают в «Итого».</summary>
    public static CpaTable Build(IReadOnlyList<CpaPostInput> posts, long campaignSpend, decimal? averageMargin, string averageMarginSource, PublicationRuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(posts);
        ArgumentNullException.ThrowIfNull(settings);

        var rows = posts.Select(p => Row(p, settings)).ToList();
        if (campaignSpend > 0)
        {
            rows.Add(Metrics(null, CampaignsTitle, null, null, null, null, campaignSpend, 0, 0, 0, null, "", false, "кампании"));
        }

        var spend = rows.Sum(r => r.Spend);
        var leads = rows.Sum(r => r.Leads);
        var sales = rows.Sum(r => r.Sales);
        var revenue = rows.Sum(r => r.Revenue);

        // Прибыль «Итого» — сумма прибыли строк: у каждой публикации своя маржа.
        var profits = rows.Select(r => r.ProfitBeforeMarketing).ToList();
        var profitKnown = profits.All(m => m.Value is not null);
        var total = TotalRow(spend, leads, sales, revenue, profitKnown ? profits.Sum(m => m.Value!.Value) : null, profitKnown);

        var warnings = new List<string>();
        if (posts.Any(p => p.MarginIsAverage && p.Margin is not null))
        {
            warnings.Add(MarketingMetrics.AverageMarginWarning);
        }

        if (averageMargin is null && posts.Any(p => p.Margin is null))
        {
            warnings.Add("У части публикаций нет себестоимости: прибыль и ROMI для них не посчитаны. " + averageMarginSource);
        }

        return new CpaTable(rows, total, settings, warnings);
    }

    private static CpaRow Row(CpaPostInput p, PublicationRuleSettings settings)
    {
        var row = Metrics(p.PostId, p.Title, p.CodeWord, p.Format, p.Offer, p.Segment, p.Spend, p.Leads, p.Sales, p.Revenue,
            p.Margin, p.MarginSource, p.MarginIsAverage, $"публикация {p.CodeWord}");

        Metric? profitPerSale = null;
        if (p.ProductProfitPerSale is { } productProfit)
        {
            profitPerSale = new Metric("profitPerSale", productProfit, MetricUnit.Money, "Прибыль с продажи = Цена − Прямые затраты",
                [new MetricInput("Цена − Прямые затраты", productProfit, p.MarginSource)], [], null);
        }
        else if (p.Sales > 0 && p.Margin is { } margin)
        {
            profitPerSale = UnitEconomics.ProfitPerSale("profitPerSale",
                new CalcInput((decimal)p.Revenue / p.Sales, $"выручка / продажи по коду {p.CodeWord}"),
                new CalcInput(margin, p.MarginSource));
        }

        var cycles = p.PreviousCycles.Append(new PublicationCycle(p.Spend, p.Leads, p.Sales, p.Views)).ToList();
        PublicationDecision decision;
        if (p.Sales < settings.MinSales || profitPerSale?.Value is not null)
        {
            decision = PublicationRules.Decide(cycles, profitPerSale?.Value ?? 0, null, settings);
        }
        else
        {
            decision = new PublicationDecision(null, PublicationDecisionKind.Observe, NoProfitPerSaleReason, []);
        }

        return row with { ProfitPerSale = profitPerSale, Decision = decision };
    }

    private static CpaRow Metrics(
        Guid? postId, string title, string? codeWord, PostFormat? format, string? offer, string? segment,
        long spend, int leads, int sales, long revenue, decimal? margin, string marginSource, bool marginIsAverage, string source)
    {
        var spendIn = new CalcInput(spend, $"расходы: {source}");
        var profit = ProfitMetric(new CalcInput(revenue, $"оплаты: {source}"), margin, marginSource, marginIsAverage, revenue == 0 && sales == 0);
        return new CpaRow(
            postId, title, codeWord, format, offer, segment, spend, leads, sales, revenue,
            MarketingMetrics.Cpl("cpl", spendIn, new CalcInput(leads, $"заявки: {source}")),
            MarketingMetrics.Cpa("cpa", spendIn, new CalcInput(sales, $"оплаты: {source}")),
            MarketingMetrics.Conversion("conversion", new CalcInput(sales, $"оплаты: {source}"), new CalcInput(leads, $"заявки: {source}")),
            profit,
            Result(profit, spendIn),
            Romi(profit, spendIn),
            null,
            null);
    }

    private static CpaRow TotalRow(long spend, int leads, int sales, long revenue, decimal? profit, bool profitKnown)
    {
        var spendIn = new CalcInput(spend, "расходы: все публикации и кампании");
        var profitMetric = new Metric("profitBeforeMarketing", profit, MetricUnit.Money,
            "Прибыль до маркетинга = Σ прибыли по строкам",
            [new MetricInput("Сумма по строкам", profit, "строки таблицы CPA")], [], profitKnown ? null : MetricLabels.NoCost);
        return new CpaRow(
            null, "Итого", null, null, null, null, spend, leads, sales, revenue,
            MarketingMetrics.Cpl("cpl", spendIn, new CalcInput(leads, "заявки: все публикации")),
            MarketingMetrics.Cpa("cpa", spendIn, new CalcInput(sales, "оплаты: все публикации")),
            MarketingMetrics.Conversion("conversion", new CalcInput(sales, "оплаты: все публикации"), new CalcInput(leads, "заявки: все публикации")),
            profitMetric,
            Result(profitMetric, spendIn),
            Romi(profitMetric, spendIn),
            null,
            null);
    }

    private static Metric ProfitMetric(CalcInput revenue, decimal? margin, string marginSource, bool marginIsAverage, bool nothingSold)
    {
        // Без продаж прибыль 0 при любой марже
        var marginIn = new CalcInput(margin ?? (nothingSold ? 0 : null), nothingSold && margin is null ? "продаж нет" : marginSource);
        var metric = MarketingMetrics.ProfitBeforeMarketingByAverageMargin("profitBeforeMarketing", revenue, marginIn);
        if (nothingSold)
        {
            metric = metric with { Warnings = [] };
        }
        else if (!marginIsAverage)
        {
            metric = metric with { Warnings = [], Formula = "Прибыль до маркетинга = Выручка × Маржа товара" };
        }

        return metric.Value is null ? metric with { EmptyLabel = MetricLabels.NoCost } : metric;
    }

    private static Metric Result(Metric profit, CalcInput spend)
    {
        var metric = MarketingMetrics.ResultAfterMarketing("resultAfterMarketing", profit.AsInput("прибыль до маркетинга"), spend);
        return metric.Value is null ? metric with { EmptyLabel = MetricLabels.NoCost } : metric;
    }

    private static Metric Romi(Metric profit, CalcInput spend)
    {
        var metric = MarketingMetrics.Romi("romi", profit.AsInput("прибыль до маркетинга"), spend);
        return metric.Value is null && profit.Value is null ? metric with { EmptyLabel = MetricLabels.NoCost } : metric;
    }
}
