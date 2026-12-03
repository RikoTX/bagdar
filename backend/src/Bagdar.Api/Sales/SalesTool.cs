using System.Globalization;
using System.Text;
using System.Text.Json;
using Bagdar.Agent.Analysis;
using Bagdar.Api.Analyses;
using Bagdar.Calc;
using Bagdar.Calc.Formulas;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Analyses;
using Bagdar.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Sales;

/// <summary>
/// Параметры анализа продаж (6.5). Days — длина периода, считается от последней продажи.
/// MarketingSpend — расходы на маркетинг за период, ₸; null — не указаны.
/// Leads — заявки за период; null — берутся из мини-CRM.
/// </summary>
public sealed record SalesParameters(int Days, long? MarketingSpend, int? Leads);

public sealed class SalesParametersValidator : AbstractValidator<SalesParameters>
{
    public SalesParametersValidator()
    {
        RuleFor(p => p.Days)
            .Must(d => SalesSummaryCalculator.AllowedDays.Contains(d))
            .WithMessage($"Период: {string.Join(", ", SalesSummaryCalculator.AllowedDays)} дней");
        RuleFor(p => p.MarketingSpend).GreaterThanOrEqualTo(0).WithMessage("Расходы не могут быть меньше нуля");
        RuleFor(p => p.Leads).GreaterThanOrEqualTo(0).WithMessage("Заявок не может быть меньше нуля");
    }
}

/// <summary>
/// Анализ продаж (6.5, FR-505–FR-507): показатели за период и к прошлому периоду, CPL, CPA, конверсия, ROMI,
/// RFM-группы клиентов и топ товаров. Все числа — формулы Bagdar.Calc, ИИ только объясняет их (FR-506).
/// Данные — загруженные продажи бизнеса: правка или исключение строки меняет input_hash и снимает подтверждение.
/// </summary>
public sealed class SalesTool(BagdarDbContext db, IValidator<SalesParameters> validator, IOptions<RfmOptions> rfmOptions) : IAnalysisTool
{
    public const string NoSalesWarning = "Продаж нет: загрузите таблицу продаж и подтвердите столбцы";

    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    internal static readonly (RfmGroup Group, string Id, string Title)[] RfmGroups =
    [
        (RfmGroup.Loyal, "rfm.loyal", "Постоянные"),
        (RfmGroup.New, "rfm.new", "Новые"),
        (RfmGroup.Lapsing, "rfm.lapsing", "Уходящие"),
        (RfmGroup.Other, "rfm.other", "Прочие"),
    ];

    public AnalysisTool Tool => AnalysisTool.Sales;

    public async Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var p = ToolParameters.Parse(parameters, validator);
        var rfm = rfmOptions.Value.ToSettings();

        var facts = await db.SaleRecords.AsNoTracking()
            .OrderBy(s => s.SoldOn).ThenBy(s => s.Id)
            .Select(s => new SaleFact(s.SoldOn, s.OrderKey, s.CustomerKey, s.ProductName, s.Variant, s.Quantity, s.Amount, s.Cost, s.Channel))
            .ToListAsync(cancellationToken);
        var datasets = await db.SalesDatasets.AsNoTracking()
            .OrderBy(d => d.CreatedAt)
            .Select(d => new { d.Id, d.FileName, d.RowCount, d.PeriodStart, d.PeriodEnd })
            .ToListAsync(cancellationToken);

        var summary = SalesSummaryCalculator.Build(facts, p.Days);
        var metrics = new List<Metric>();
        var tables = new List<AnalysisTable>();
        var warnings = new List<string>();
        var dataLines = new StringBuilder();
        var refs = new List<InsightRef>();

        int? crmLeads = null;
        if (summary.HasData && summary.Period is { } period)
        {
            // Заявки за тот же период — из мини-CRM, если человек не указал их сам
            if (p.Leads is null)
            {
                var from = new DateTimeOffset(period.Start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                var to = new DateTimeOffset(period.End.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                crmLeads = await db.Leads.AsNoTracking().CountAsync(l => l.CreatedAt >= from && l.CreatedAt < to, cancellationToken);
            }

            var label = $"{period.Start:dd.MM.yyyy}–{period.End:dd.MM.yyyy}";
            var previousLabel = summary.PreviousPeriod is { } pp ? $"{pp.Start:dd.MM.yyyy}–{pp.End:dd.MM.yyyy}" : "прошлый период";
            dataLines.Append("Период: ").Append(label).Append(", прошлый период: ").AppendLine(previousLabel);

            // Показатели за период и к прошлому периоду
            var kpiRows = new List<IReadOnlyList<AnalysisCell>>();
            foreach (var kpi in summary.Kpis)
            {
                var current = kpi.Current with { Id = kpi.Id };
                var previous = kpi.Previous with { Id = $"{kpi.Id}.previous" };
                var change = kpi.Change with { Id = $"{kpi.Id}.change" };
                metrics.AddRange([current, previous, change]);
                kpiRows.Add([AnalysisCell.OfText(kpi.Title), AnalysisCell.OfMetric(current.Id), AnalysisCell.OfMetric(previous.Id), AnalysisCell.OfMetric(change.Id)]);
                refs.Add(new InsightRef(current.Id, kpi.Title));
                dataLines.Append('[').Append(current.Id).Append("] ").Append(kpi.Title).Append(": ").Append(Shown(current))
                    .Append("; прошлый период: ").Append(Shown(previous)).Append("; изменение: ").AppendLine(Shown(change));
            }

            tables.Add(new AnalysisTable("Показатели за период", ["Показатель", label, previousLabel, "Изменение"], kpiRows));

            // Маркетинг (8.2): расходы и заявки → CPL, CPA, конверсия, ROMI, итог после маркетинга
            var orders = summary.Kpis.First(k => k.Id == "orders").Current;
            var profit = summary.Kpis.First(k => k.Id == "gross_profit").Current;
            var spend = new CalcInput(p.MarketingSpend, p.MarketingSpend is null ? "расходы на маркетинг не указаны" : $"параметр: расходы на маркетинг за {label}");
            var leadsCount = p.Leads ?? crmLeads;
            var leads = new CalcInput(leadsCount, p.Leads is not null ? $"параметр: заявки за {label}" : $"мини-CRM: заявки за {label}");
            var cpl = MarketingMetrics.Cpl("cpl", spend, leads);
            var cpa = MarketingMetrics.Cpa("cpa", spend, orders.AsInput($"расчёт: заказы за {label}"));
            var conversion = MarketingMetrics.Conversion("conversion", orders.AsInput($"расчёт: заказы за {label}"), leads);
            var romi = MarketingMetrics.Romi("romi", profit.AsInput($"расчёт: валовая прибыль за {label}"), spend);
            var after = MarketingMetrics.ResultAfterMarketing("after_marketing", profit.AsInput($"расчёт: валовая прибыль за {label}"), spend);
            metrics.AddRange([cpl, cpa, conversion, romi, after]);
            (Metric Metric, string Title)[] marketing =
            [
                (cpl, "CPL — стоимость заявки"),
                (cpa, "CPA — стоимость продажи"),
                (conversion, "Конверсия заявки в продажу"),
                (romi, "ROMI"),
                (after, "Итог после маркетинга"),
            ];
            var marketingRows = new List<IReadOnlyList<AnalysisCell>>
            {
                new[] { AnalysisCell.OfText("Расходы на маркетинг, ₸"), p.MarketingSpend is { } s ? AnalysisCell.OfNumber(s) : AnalysisCell.OfText("нет данных") },
                new[] { AnalysisCell.OfText("Заявки"), leadsCount is { } l ? AnalysisCell.OfNumber(l) : AnalysisCell.OfText("нет данных") },
            };
            foreach (var (metric, title) in marketing)
            {
                marketingRows.Add([AnalysisCell.OfText(title), AnalysisCell.OfMetric(metric.Id)]);
                refs.Add(new InsightRef(metric.Id, title));
                dataLines.Append('[').Append(metric.Id).Append("] ").Append(title).Append(": ").AppendLine(Shown(metric));
            }

            tables.Add(new AnalysisTable("Маркетинг", ["Показатель", "Значение"], marketingRows));
            if (p.MarketingSpend is null)
            {
                warnings.Add("Расходы на маркетинг не указаны: CPL, CPA и ROMI не посчитаны. Укажите расходы за период и пересчитайте");
            }

            if (leadsCount is 0)
            {
                warnings.Add("Заявок за период нет: CPL и конверсия не посчитаны");
            }

            // RFM (8.3): R — дней от последней покупки до конца данных, F — заказов, M — сумма покупок
            var withCustomer = facts.Where(f => f.CustomerKey is not null).ToList();
            if (withCustomer.Count > 0)
            {
                var end = facts.Max(f => f.SoldOn);
                var customers = withCustomer
                    .GroupBy(f => f.CustomerKey!, StringComparer.Ordinal)
                    .Select(g => new RfmCustomer(
                        end.DayNumber - g.Max(f => f.SoldOn).DayNumber,
                        g.Select(f => f.OrderKey).Distinct(StringComparer.Ordinal).Count(),
                        g.Sum(f => f.Amount)))
                    .Select(c => (Customer: c, Result: RfmRules.Classify(c, rfm)))
                    .ToList();
                var rfmRows = new List<IReadOnlyList<AnalysisCell>>();
                foreach (var (group, id, title) in RfmGroups)
                {
                    var members = customers.Where(c => c.Result.Group == group).ToList();
                    var shareMetric = SalesMetrics.RfmGroupShare(
                        id,
                        title,
                        new CalcInput(members.Count, $"RFM по загруженным продажам: клиенты группы «{title}»"),
                        new CalcInput(customers.Count, "RFM по загруженным продажам: клиенты с телефоном или именем"));
                    metrics.Add(shareMetric);
                    var suggestion = group == RfmGroup.Other ? null : RfmRules.Classify(SampleFor(group, rfm), rfm).Suggestion;
                    rfmRows.Add(
                    [
                        AnalysisCell.OfText(title),
                        AnalysisCell.OfNumber(members.Count),
                        AnalysisCell.OfMetric(shareMetric.Id),
                        AnalysisCell.OfNumber(members.Sum(m => m.Customer.Monetary)),
                        AnalysisCell.OfText(suggestion ?? "—"),
                    ]);
                    refs.Add(new InsightRef(shareMetric.Id, $"RFM: {title}"));
                    dataLines.Append('[').Append(shareMetric.Id).Append("] RFM-группа «").Append(title).Append("»: клиентов ")
                        .Append(members.Count.ToString(Ru)).Append(", доля ").Append(Shown(shareMetric)).Append(", сумма покупок ")
                        .Append(members.Sum(m => m.Customer.Monetary).ToString("#,0", Ru)).AppendLine(" ₸");
                }

                tables.Add(new AnalysisTable("RFM-группы клиентов", ["Группа", "Клиентов", "Доля", "Сумма покупок, ₸", "Что предложить"], rfmRows));
            }
            else
            {
                warnings.Add("В продажах нет столбца с клиентом: RFM-группы не посчитаны");
            }

            if (summary.TopProducts.Count > 0)
            {
                tables.Add(new AnalysisTable(
                    "Топ товаров по выручке",
                    ["Товар", "Продано, шт.", "Выручка, ₸", "Прошлый период, ₸"],
                    summary.TopProducts.Select(t => (IReadOnlyList<AnalysisCell>)
                    [
                        AnalysisCell.OfText(t.Variant is null ? t.Name : $"{t.Name} ({t.Variant})"),
                        AnalysisCell.OfNumber(t.Units),
                        AnalysisCell.OfNumber(t.Revenue),
                        AnalysisCell.OfNumber(t.PreviousRevenue),
                    ]).ToList()));
            }

            warnings.AddRange(metrics.SelectMany(m => m.Warnings).Distinct(StringComparer.Ordinal));
        }
        else
        {
            warnings.Add(NoSalesWarning);
        }

        var output = new AnalysisOutput(
            metrics,
            tables,
            [
                $"Период считается от последней продажи в данных: {p.Days} дней и столько же дней до него",
                "Отменённые и возвращённые заказы не учтены, повторы строк пропущены при загрузке",
                "CPA = расходы на маркетинг / заказы за период; ROMI — по валовой прибыли продаж, у которых известна себестоимость",
                $"RFM: активный — покупал не позже {rfm.ActiveMaxDays} дней до конца данных, постоянный — от {rfm.LoyalMinPurchases} заказов, уходящий — не покупал больше {rfm.LapsingAfterDays} дней",
            ],
            warnings);

        var sources = datasets
            .Select(d => new AnalysisSource("dataset", $"{d.FileName}: {d.RowCount} строк, {d.PeriodStart:dd.MM.yyyy}–{d.PeriodEnd:dd.MM.yyyy}", d.Id))
            .ToList();
        if (summary.HasData && p.Leads is null)
        {
            sources.Add(new AnalysisSource("leads", $"Мини-CRM: заявок за период {crmLeads}", null));
        }

        sources.Add(new AnalysisSource("parameters", "Период, расходы на маркетинг и заявки, введённые пользователем", null));

        var json = JsonSerializer.Serialize(p, AnalysisJson.Options);
        return new ToolRun(
            json,
            sources,
            AnalysisJson.InputHash(Tool, p, new { facts, crmLeads, rfm }),
            output,
            summary.HasData ? BuildInsights(refs, dataLines.ToString()) : null);
    }

    private static InsightsTask BuildInsights(List<InsightRef> refs, string data) =>
        new(
            "По готовым показателям продаж напиши 3–5 коротких выводов для владельца малого бизнеса: что растёт, что проседает " +
            "и что сделать на этой неделе. Пример хорошего вывода: «Средний чек вырос, а заказов меньше — верните уходящих клиентов напоминанием».",
            [
                new InsightKind("growth", "Что растёт", "показатель, который улучшился к прошлому периоду, и почему это важно"),
                new InsightKind("problem", "Что проседает", "показатель, который ухудшился или выглядит слабым, и чем это грозит"),
                new InsightKind("action", "Что сделать", "одно конкретное действие на неделю, которое следует из цифр"),
            ],
            refs,
            data,
            3,
            5,
            [
                "Пиши только о показателях из данных. Нет значения («нет данных», «нет расходов») — не делай по нему вывод.",
                "Не придумывай причины, которых нет в данных, и не обещай результат.",
                "Не советуй скидки и акции с конкретным размером: их размер решает владелец.",
            ],
            []);

    /// <summary>Клиент, который точно попадает в группу: чтобы взять подсказку «что предложить» из правил 8.3.</summary>
    internal static RfmCustomer SampleFor(RfmGroup group, RfmSettings s) => group switch
    {
        RfmGroup.Loyal => new RfmCustomer(0, s.LoyalMinPurchases, 0),
        RfmGroup.New => new RfmCustomer(0, 1, 0),
        _ => new RfmCustomer(s.LapsingAfterDays + 1, s.LoyalMinPurchases, 0),
    };

    private static string Shown(Metric metric)
    {
        if (metric.DisplayValue is not { } value)
        {
            return metric.EmptyLabel ?? MetricLabels.NoData;
        }

        return metric.Unit switch
        {
            MetricUnit.Money => $"{value.ToString("#,0", Ru)} ₸",
            MetricUnit.Percent or MetricUnit.Share => $"{value.ToString("0.#", Ru)} %",
            _ => value.ToString("#,0.#", Ru),
        };
    }
}
