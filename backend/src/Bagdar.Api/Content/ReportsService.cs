using System.Text.Json;
using System.Text.Json.Serialization;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Knowledge;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Content;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Content;

/// <summary>
/// Недельный отчёт и таблица CPA (6.12). Здесь только сбор данных из базы, формулы — в <see cref="CpaCalculator"/>.
/// Таблица CPA считается при каждом запросе, поэтому отметка оплаты меняет её сразу (FR-1204).
/// Решение по публикации принимает человек: система только предлагает.
/// </summary>
public sealed class ReportsService(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region)
{
    /// <summary>Значения правил 8.3.3 по умолчанию, пока в настройках бизнеса их нет.</summary>
    private const int DefaultMinSales = 3;
    private const int DefaultStopCycles = 3;
    private const int DefaultScaleCycles = 2;

    /// <summary>Итоговый отчёт — с 9-го дня после начала периода (FR-1201).</summary>
    private const int FinalAfterDays = 9;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public async Task<CpaReportResponse> CpaAsync(CancellationToken ct)
    {
        var data = await LoadAsync(ct);

        // В таблице — всё, по чему есть что считать: опубликованные, с расходами или с заявками
        var posts = data.Posts
            .Where(p => p.Status == PostStatus.Published || data.Spend.ContainsKey(p.Id) || data.Leads.ContainsKey(p.Id))
            .ToList();
        var table = Table(data, posts, data.CampaignExpenses.Sum(e => e.Amount));
        return new CpaReportResponse(table, await LatestDecisionsAsync(ct));
    }

    public async Task<OperationResult<DecisionResponse>> DecideAsync(DecisionRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = (await CpaAsync(ct)).Table.Rows.FirstOrDefault(r => r.PostId == request.PostId);
        if (row is null)
        {
            return OperationError.NotFound("Публикация не найдена в таблице CPA");
        }

        // Что предлагала система в момент решения — сохраняется рядом с решением человека
        var decision = new Decision
        {
            PostId = request.PostId,
            RuleCode = row.Decision?.RuleCode,
            Recommendation = row.Decision?.Reason ?? "Нет рекомендации",
            HumanDecision = request.Decision,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            DecidedByUserId = userId,
            CheckOn = request.CheckOn,
        };
        db.Decisions.Add(decision);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "post.decision_made",
            ObjectType = "post",
            ObjectId = request.PostId,
            AiProposalJson = JsonSerializer.Serialize(new { decision.RuleCode, decision.Recommendation }, Json),
            AfterJson = JsonSerializer.Serialize(new { decision = request.Decision, decision.Comment, decision.CheckOn }, Json),
        });
        await db.SaveChangesAsync(ct);
        return (await ToResponsesAsync([decision], ct))[0];
    }

    /// <summary>Собрать отчёт за 7 дней и сохранить снимок. Без даты — последние 7 дней.</summary>
    public async Task<OperationResult<WeeklyReportResponse>> BuildWeeklyAsync(DateOnly? periodStart, Guid userId, CancellationToken ct)
    {
        var today = Today();
        var start = periodStart ?? today.AddDays(-6);
        if (start > today)
        {
            return OperationError.Invalid(nameof(WeeklyReportRequest.PeriodStart), "Период ещё не начался");
        }

        var end = start.AddDays(6);
        var data = await LoadAsync(ct);
        var posts = data.Posts.Where(p => p.PublishOn >= start && p.PublishOn <= end).ToList();
        var campaignSpend = data.CampaignExpenses.Where(e => e.SpentOn >= start && e.SpentOn <= end).Sum(e => e.Amount);
        var table = Table(data, posts, campaignSpend);

        var metrics = posts.Select(p => data.Metrics.GetValueOrDefault(p.Id)).OfType<PostMetric>().ToList();
        var offers = table.Rows
            .Where(r => r.PostId is not null)
            .GroupBy(r => (Offer: r.Offer ?? "без оффера", Segment: r.Segment ?? "без сегмента"))
            .Select(g => new WeeklyOffer(g.Key.Offer, g.Key.Segment, g.Count(), g.Sum(r => r.Leads), g.Sum(r => r.Sales), g.Sum(r => r.Revenue)))
            .OrderByDescending(o => o.Revenue).ThenByDescending(o => o.Leads)
            .ToList();

        var content = new WeeklyReportData(
            posts.Count,
            new WeeklyAttention(
                Sum(metrics, m => m.Views),
                Sum(metrics, m => m.Reach),
                Average(metrics, m => m.SkipRate3s),
                Average(metrics, m => m.AverageWatchSeconds)),
            new WeeklyInterest(
                Sum(metrics, m => m.Likes),
                Sum(metrics, m => m.Comments),
                Sum(metrics, m => m.Saves),
                Sum(metrics, m => m.Shares)),
            table.Total.Leads,
            table.Total.Sales,
            table.Total.Revenue,
            table,
            offers);

        var report = new WeeklyReport
        {
            PeriodStart = start,
            PeriodEnd = end,
            Kind = today >= start.AddDays(FinalAfterDays) ? WeeklyReportKind.Final : WeeklyReportKind.Preliminary,
            DataJson = JsonSerializer.Serialize(content, Json),
            CreatedByUserId = userId,
        };
        db.WeeklyReports.Add(report);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "report.weekly_built",
            ObjectType = "weekly_report",
            ObjectId = report.Id,
            AfterJson = JsonSerializer.Serialize(new { report.PeriodStart, report.PeriodEnd, report.Kind }, Json),
        });
        await db.SaveChangesAsync(ct);
        return Response(report, content);
    }

    public async Task<IReadOnlyList<WeeklyReportResponse>> WeeklyListAsync(CancellationToken ct)
    {
        var reports = await db.WeeklyReports.AsNoTracking().OrderByDescending(r => r.CreatedAt).Take(20).ToListAsync(ct);
        return reports.Select(r => Response(r, JsonSerializer.Deserialize<WeeklyReportData>(r.DataJson, Json)!)).ToList();
    }

    private static WeeklyReportResponse Response(WeeklyReport r, WeeklyReportData data) =>
        new(r.Id, r.PeriodStart, r.PeriodEnd, r.Kind, data, r.CreatedAt);

    private static long? Sum(List<PostMetric> metrics, Func<PostMetric, long?> value) =>
        metrics.Any(m => value(m) is not null) ? metrics.Sum(m => value(m) ?? 0) : null;

    private static decimal? Average(List<PostMetric> metrics, Func<PostMetric, decimal?> value)
    {
        var known = metrics.Select(value).OfType<decimal>().ToList();
        return known.Count == 0 ? null : Math.Round(known.Average(), 1);
    }

    private sealed record ReportData(
        List<Post> Posts,
        Dictionary<Guid, long> Spend,
        List<Expense> CampaignExpenses,
        Dictionary<Guid, int> Leads,
        Dictionary<Guid, (int Count, long Revenue)> Sales,
        Dictionary<Guid, PostMetric> Metrics,
        Dictionary<Guid, Product> Products,
        decimal? AverageMargin,
        PublicationRuleSettings Settings);

    private async Task<ReportData> LoadAsync(CancellationToken ct)
    {
        var posts = await db.Posts.AsNoTracking().OrderByDescending(p => p.PublishOn).ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking().ToListAsync(ct);
        var leads = await db.Leads.AsNoTracking()
            .Where(l => l.PostId != null)
            .Select(l => new { l.Id, PostId = l.PostId!.Value })
            .ToListAsync(ct);
        var postByLead = leads.ToDictionary(l => l.Id, l => l.PostId);
        var leadIds = postByLead.Keys.ToList();
        var sales = await db.Sales.AsNoTracking().Where(s => leadIds.Contains(s.LeadId)).Select(s => new { s.LeadId, s.Amount }).ToListAsync(ct);
        var metrics = await db.PostMetrics.AsNoTracking().ToListAsync(ct);
        var products = await db.Products.AsNoTracking().ToListAsync(ct);
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);

        // Средняя маржа каталога — только по активным товарам с известной себестоимостью
        var margins = products.Where(p => p.Active && p.DirectCost > 0 && p.Price > 0).Select(Margin).ToList();

        return new ReportData(
            posts,
            expenses.Where(e => e.PostId is not null).GroupBy(e => e.PostId!.Value).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount)),
            expenses.Where(e => e.PostId is null).ToList(),
            leads.GroupBy(l => l.PostId).ToDictionary(g => g.Key, g => g.Count()),
            sales.GroupBy(s => postByLead[s.LeadId]).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(s => s.Amount))),
            metrics.GroupBy(m => m.PostId).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.SnapshotOn).ThenByDescending(m => m.CreatedAt).First()),
            products.ToDictionary(p => p.Id),
            margins.Count == 0 ? null : margins.Average(),
            new PublicationRuleSettings(
                business.MinSales ?? DefaultMinSales,
                business.StopCycles ?? DefaultStopCycles,
                business.ScaleCycles ?? DefaultScaleCycles,
                MinLeadsPer1000Views: null));
    }

    private static decimal Margin(Product p) => (decimal)(p.Price - p.DirectCost) / p.Price;

    private static CpaTable Table(ReportData data, List<Post> posts, long campaignSpend)
    {
        const string averageSource = "средняя маржа по каталогу";
        var byId = data.Posts.ToDictionary(p => p.Id);
        var inputs = posts.Select(post =>
        {
            var product = post.ProductId is { } pid && data.Products.TryGetValue(pid, out var found) && found.DirectCost > 0 && found.Price > 0
                ? found
                : null;
            var sales = data.Sales.GetValueOrDefault(post.Id);
            return new CpaPostInput(
                post.Id,
                post.Topic,
                post.CodeWord,
                post.Format,
                post.Offer,
                post.Segment,
                data.Spend.GetValueOrDefault(post.Id),
                data.Leads.GetValueOrDefault(post.Id),
                sales.Count,
                sales.Revenue,
                data.Metrics.GetValueOrDefault(post.Id)?.Views,
                product is null ? data.AverageMargin : Margin(product),
                product is null ? averageSource : $"товар «{product.Name}»",
                product is null,
                product is null ? null : product.Price - product.DirectCost,
                PreviousCycles(data, byId, post));
        }).ToList();

        return CpaCalculator.Build(inputs, campaignSpend, data.AverageMargin, "Укажите себестоимость товаров в каталоге.", data.Settings);
    }

    /// <summary>Циклы публикаций, повтором которых эта является, от старого к новому.</summary>
    private static List<PublicationCycle> PreviousCycles(ReportData data, Dictionary<Guid, Post> byId, Post post)
    {
        var cycles = new List<PublicationCycle>();
        var seen = new HashSet<Guid> { post.Id };
        var current = post;
        while (current.RepeatOfPostId is { } previousId && seen.Add(previousId) && byId.TryGetValue(previousId, out var previous))
        {
            cycles.Insert(0, new PublicationCycle(
                data.Spend.GetValueOrDefault(previous.Id),
                data.Leads.GetValueOrDefault(previous.Id),
                data.Sales.GetValueOrDefault(previous.Id).Count,
                data.Metrics.GetValueOrDefault(previous.Id)?.Views));
            current = previous;
        }

        return cycles;
    }

    private async Task<List<DecisionResponse>> LatestDecisionsAsync(CancellationToken ct)
    {
        var all = await db.Decisions.AsNoTracking().ToListAsync(ct);
        return await ToResponsesAsync(all.GroupBy(d => d.PostId).Select(g => g.OrderByDescending(d => d.CreatedAt).First()).ToList(), ct);
    }

    private async Task<List<DecisionResponse>> ToResponsesAsync(List<Decision> decisions, CancellationToken ct)
    {
        var userIds = decisions.Select(d => d.DecidedByUserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        return decisions.Select(d => new DecisionResponse(
            d.Id, d.PostId, d.RuleCode, d.Recommendation, d.HumanDecision, d.Comment, names.GetValueOrDefault(d.DecidedByUserId), d.CheckOn, d.CreatedAt)).ToList();
    }

    private DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
    }
}
