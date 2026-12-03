using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bagdar.Agent.Analysis;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Market;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Analyses;

/// <summary>
/// Сравнение с конкурентами (6.7): таблица по критериям FR-702 из ручного ввода, источники и даты (FR-704),
/// выводы ИИ «сильнее, слабее, свободная позиция» (FR-705). Продажи и прибыль конкурентов не оцениваются (FR-706).
/// </summary>
public sealed partial class CompetitorsTool(BagdarDbContext db, TimeProvider time) : IAnalysisTool
{
    public const int MinCompetitors = 3;
    public const int StaleAfterDays = 90;

    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static readonly IReadOnlyDictionary<CompetitorCriterion, string> Titles = new Dictionary<CompetitorCriterion, string>
    {
        [CompetitorCriterion.Followers] = "Подписчики",
        [CompetitorCriterion.PostsPerWeek] = "Публикаций в неделю",
        [CompetitorCriterion.EngagementRate] = "Вовлечённость, %",
        [CompetitorCriterion.Prices] = "Цены",
        [CompetitorCriterion.Offers] = "Офферы",
        [CompetitorCriterion.Delivery] = "Доставка",
        [CompetitorCriterion.Payment] = "Оплата",
        [CompetitorCriterion.ResponseMinutes] = "Время ответа, мин",
        [CompetitorCriterion.Complaints] = "Частые жалобы",
        [CompetitorCriterion.Content] = "Темы и форматы контента",
    };

    public static readonly IReadOnlyDictionary<DataSource, string> SourceTitles = new Dictionary<DataSource, string>
    {
        [DataSource.Api] = "API",
        [DataSource.PublicPage] = "публичная страница",
        [DataSource.TwoGis] = "2ГИС",
        [DataSource.MysteryShopper] = "тайный покупатель",
        [DataSource.Manual] = "ручной ввод",
    };

    public AnalysisTool Tool => AnalysisTool.Competitors;

    public async Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var rows = await db.Competitors.AsNoTracking().Include(c => c.Values)
            .OrderByDescending(c => c.IsSelf).ThenBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var self = rows.FirstOrDefault(r => r.IsSelf);
        var competitors = rows.Where(r => !r.IsSelf).ToList();
        var errors = new Dictionary<string, string[]>();
        if (self is null || self.Values.Count == 0)
        {
            errors["self"] = ["Заполните строку «Наш бизнес»: без неё не с чем сравнивать"];
        }

        if (competitors.Count < MinCompetitors)
        {
            errors["competitors"] = [$"Добавьте хотя бы {MinCompetitors} конкурентов, сейчас {competitors.Count}"];
        }

        if (errors.Count > 0)
        {
            throw new AnalysisParametersException(errors);
        }

        var ordered = rows;
        var criteria = Enum.GetValues<CompetitorCriterion>();
        var table = new List<IReadOnlyList<AnalysisCell>>();
        foreach (var criterion in criteria)
        {
            var cells = new List<AnalysisCell> { AnalysisCell.OfText(Titles[criterion]) };
            foreach (var row in ordered)
            {
                var value = row.Values.FirstOrDefault(v => v.Criterion == criterion);
                cells.Add(value switch
                {
                    null => AnalysisCell.OfText("нет данных"),
                    { Number: { } n } => AnalysisCell.OfNumber(n),
                    _ => AnalysisCell.OfText(value.Text ?? "нет данных"),
                });
            }

            table.Add(cells);
        }

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var sources = new List<IReadOnlyList<AnalysisCell>>();
        var warnings = new List<string>();
        foreach (var row in ordered)
        {
            foreach (var value in row.Values.OrderBy(v => v.Criterion))
            {
                sources.Add(
                [
                    AnalysisCell.OfText(Label(row)),
                    AnalysisCell.OfText(Titles[value.Criterion].Split(',')[0]),
                    AnalysisCell.OfText(SourceTitles[value.Source]),
                    AnalysisCell.OfText(value.CheckedOn.ToString("dd.MM.yyyy", Ru)),
                ]);
            }

            var stale = row.Values.Where(v => v.CheckedOn < today.AddDays(-StaleAfterDays)).Select(v => Titles[v.Criterion].Split(',')[0]).ToList();
            if (stale.Count > 0)
            {
                warnings.Add($"{Label(row)}: значения старше {StaleAfterDays} дней — {string.Join(", ", stale)}. Проверьте заново");
            }

            var missing = criteria.Where(c => row.Values.All(v => v.Criterion != c)).Select(c => Titles[c].Split(',')[0]).ToList();
            if (missing.Count > 0)
            {
                warnings.Add($"{Label(row)}: нет данных — {string.Join(", ", missing)}");
            }
        }

        var output = new AnalysisOutput(
            [],
            [
                new AnalysisTable("Сравнение с конкурентами", ["Критерий", .. ordered.Select(Label)], table),
                new AnalysisTable("Источники и даты проверки", ["Компания", "Критерий", "Источник", "Дата проверки"], sources),
            ],
            [
                "Значения введены вручную, у каждого указаны источник и дата проверки",
                "Продажи и прибыль конкурентов не оцениваются: этих данных нет в открытом доступе",
            ],
            warnings);

        var data = ordered.Select(r => new
        {
            r.Id,
            r.Name,
            r.Account,
            r.IsSelf,
            values = r.Values.OrderBy(v => v.Criterion).Select(v => new { v.Criterion, v.Number, v.Text, v.Source, v.CheckedOn }),
        }).ToList();
        var empty = new { };
        return new ToolRun(
            JsonSerializer.Serialize(empty, AnalysisJson.Options),
            ordered.Select(r => new AnalysisSource("competitor", Label(r), r.Id)).ToList(),
            AnalysisJson.InputHash(Tool, empty, data),
            output,
            BuildInsights(ordered, criteria));
    }

    private static InsightsTask BuildInsights(List<Competitor> rows, CompetitorCriterion[] criteria)
    {
        var text = new StringBuilder();
        foreach (var criterion in criteria)
        {
            text.Append('[').Append(RefId(criterion)).Append("] ").Append(Titles[criterion]).AppendLine(":");
            foreach (var row in rows)
            {
                var value = row.Values.FirstOrDefault(v => v.Criterion == criterion);
                var shown = value switch
                {
                    null => "нет данных",
                    { Number: { } n } => n.ToString("#,0.##", Ru),
                    _ => value.Text ?? "нет данных",
                };
                text.Append("  ").Append(Label(row)).Append(": ").AppendLine(shown);
            }
        }

        return new InsightsTask(
            "По таблице сравнения напиши, где наш бизнес сильнее конкурентов, где слабее и какая позиция на рынке свободна. " +
            "Пример хорошего вывода: «против конкурента А показывать быстрый ответ; свою доставку исправить раньше, чем обещать».",
            [
                new InsightKind("strength", "Где мы сильнее", "где наш бизнес сильнее и как это показывать клиентам"),
                new InsightKind("weakness", "Где мы слабее", "где наш бизнес слабее и что исправить первым"),
                new InsightKind("free_position", "Свободная позиция", "чего не делает никто из конкурентов и что можно занять"),
            ],
            criteria.Select(c => new InsightRef(RefId(c), Titles[c])).ToList(),
            text.ToString(),
            3,
            6,
            [
                "Нет данных по критерию — не делай по нему вывод.",
                "Не пиши о продажах, выручке, прибыли и доходах конкурентов: этих данных нет.",
                "Называй конкурентов так, как они названы в данных.",
            ],
            [(CompetitorMoney(), "нельзя писать о продажах, выручке и прибыли конкурентов — этих данных нет")]);
    }

    /// <summary>Id критерия в ссылках выводов ИИ: followers, postsPerWeek …</summary>
    public static string RefId(CompetitorCriterion criterion)
    {
        var name = criterion.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static string Label(Competitor row) => row.IsSelf ? $"Наш бизнес ({row.Name})" : row.Name;

    [GeneratedRegex(@"выручк|прибыл|оборот|доход|продаж", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompetitorMoney();
}
