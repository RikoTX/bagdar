using System.Globalization;
using System.Text.Json;
using Bagdar.Agent.Content;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Analyses;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Content;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Content;

/// <summary>
/// Контент-план и карточки публикаций (6.11): ручные карточки, план на неделю и тексты от ИИ, утверждение человеком,
/// отметка ручной публикации со ссылкой. Каждое изменение — в журнал. Расходы и метрики здесь только читаются.
/// </summary>
public sealed class ContentService(BagdarDbContext db, AiJsonRunner ai, BusinessFacts facts, AnalysisService analyses, TimeProvider time)
{
    public const string ObjectType = "post";

    /// <summary>Сколько прошлых публикаций с результатами показывать модели.</summary>
    private const int MaxPastResults = 20;

    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    private static readonly OperationError NotFound = OperationError.NotFound("Карточка публикации не найдена");

    /// <summary>Карточки с датой публикации в периоде, по дате и времени создания.</summary>
    public async Task<IReadOnlyList<PostResponse>> ListAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var posts = await db.Posts.AsNoTracking()
            .Where(p => p.PublishOn >= from && p.PublishOn <= to)
            .OrderBy(p => p.PublishOn).ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);
        return await ToResponsesAsync(posts, ct);
    }

    public async Task<OperationResult<PostResponse>> CreateAsync(PostRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var post = new Post { CodeWord = CodeWords.Normalize(request.CodeWord), Topic = request.Topic.Trim() };
        if (await CheckAsync(post, request, ct) is { } error)
        {
            return error;
        }

        Apply(post, request);
        post.Status = PostWorkflow.DraftStatus(post);
        db.Posts.Add(post);
        Audit("post.created", post, userId, null);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(post, ct);
    }

    /// <summary>Правка карточки. У утверждённой карточки утверждение снимается: подтверждение не переносится на новый текст.</summary>
    public async Task<OperationResult<PostResponse>> UpdateAsync(Guid id, PostRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var post = await db.Posts.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (post is null)
        {
            return NotFound;
        }

        if (PostWorkflow.EditBlocked(post) is { } blocked)
        {
            return InvalidStatus(blocked);
        }

        if (await CheckAsync(post, request, ct) is { } error)
        {
            return error;
        }

        var before = Snapshot(post);
        Apply(post, request);
        if (db.Entry(post).State != EntityState.Modified)
        {
            return await ToResponseAsync(post, ct);
        }

        PostWorkflow.ResetApproval(post);
        Audit("post.updated", post, userId, before);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(post, ct);
    }

    public async Task<OperationError?> DeleteAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var post = await db.Posts.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (post is null)
        {
            return NotFound;
        }

        if (PostWorkflow.DeleteBlocked(post) is { } blocked)
        {
            return InvalidStatus(blocked);
        }

        db.Posts.Remove(post);
        db.AuditLog.Add(Entry("post.deleted", post, userId, Snapshot(post), null));
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Утверждение человеком (FR-1101): итоговый текст фиксируется, кто и когда — в карточке и журнале.</summary>
    public async Task<OperationResult<PostResponse>> ApproveAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var post = await db.Posts.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (post is null)
        {
            return NotFound;
        }

        if (PostWorkflow.ApproveBlocked(post) is { } blocked)
        {
            return InvalidStatus(blocked);
        }

        var before = Snapshot(post);
        PostWorkflow.Approve(post, userId, time.GetUtcNow());
        Audit("post.approved", post, userId, before);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(post, ct);
    }

    /// <summary>Человек опубликовал вручную и вставил ссылку (FR-1104).</summary>
    public async Task<OperationResult<PostResponse>> PublishedAsync(Guid id, PublishedRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var post = await db.Posts.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (post is null)
        {
            return NotFound;
        }

        if (PostWorkflow.PublishBlocked(post) is { } blocked)
        {
            return InvalidStatus(blocked);
        }

        var before = Snapshot(post);
        PostWorkflow.MarkPublished(post, request.Link, time.GetUtcNow());
        Audit("post.published", post, userId, before);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(post, ct);
    }

    /// <summary>
    /// ИИ предлагает контент-план на неделю (FR-1101, FR-1103) по выводам подтверждённых анализов и прошлым результатам.
    /// Идеи сохраняются карточками «на проверке» с черновиком ИИ; утверждает человек.
    /// </summary>
    public async Task<OperationResult<GeneratePlanResponse>> GeneratePlanAsync(GeneratePlanRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var findings = await analyses.ApprovedFindingsAsync(ct);
        if (findings.Count == 0)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.NotApproved,
                "Контент-план строится по подтверждённому анализу. Сначала подтвердите анализ продаж, рынка или рентабельности");
        }

        var sheet = await facts.LoadAsync(30, ct);
        var taken = (await db.Posts.AsNoTracking().Select(p => p.CodeWord).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var context = new ContentPlanContext(
            sheet.BusinessName, sheet.Lines, sheet.HasActivePromotions, findings, await PastResultsAsync(ct), taken, request.WeekStart, request.Count);

        var outcome = await ai.RunAsync(
            "content_plan",
            ContentPlanAgent.PlanMessages(context),
            output => ContentPlanAgent.CheckPlan(output, context),
            (previous, errors) => ContentPlanAgent.PlanRetryMessages(context, previous, errors),
            ct);

        var created = new List<Post>();
        if (outcome.Value is { } planned)
        {
            foreach (var idea in planned)
            {
                var post = new Post
                {
                    PublishOn = idea.PublishOn,
                    Format = PostWorkflow.ParseFormat(idea.Format) ?? throw new InvalidOperationException("Формат прошёл проверку, но не распознан"),
                    Goal = PostWorkflow.ParseGoal(idea.Goal) ?? throw new InvalidOperationException("Цель прошла проверку, но не распознана"),
                    Segment = Blank(idea.Segment),
                    Offer = Blank(idea.Offer),
                    Topic = idea.Topic.Trim(),
                    CodeWord = CodeWords.Normalize(idea.CodeWord),
                    AiDraft = idea.Text,
                    IsAiGenerated = true,
                };
                post.Status = PostWorkflow.DraftStatus(post);
                db.Posts.Add(post);
                created.Add(post);
            }

            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.Agent,
                Action = "post.plan_generated",
                ObjectType = ObjectType,
                ObjectId = created.Count > 0 ? created[0].Id : null,
                AiProposalJson = JsonSerializer.Serialize(planned, AuditJson),
                AfterJson = JsonSerializer.Serialize(new { requestedBy = userId, request.WeekStart, posts = created.Select(p => p.Id) }, AuditJson),
            });
        }

        await db.SaveChangesAsync(ct);
        return new GeneratePlanResponse(await ToResponsesAsync(created, ct), outcome.Failure);
    }

    /// <summary>ИИ пишет текст или сценарий для карточки (FR-1103). Черновик хранится отдельно от текста человека.</summary>
    public async Task<OperationResult<PostAiResponse>> AiDraftAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var post = await db.Posts.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (post is null)
        {
            return NotFound;
        }

        if (PostWorkflow.AiDraftBlocked(post) is { } blocked)
        {
            return InvalidStatus(blocked);
        }

        var sheet = await facts.LoadAsync(30, ct);
        var card = new List<string>
        {
            $"Дата: {post.PublishOn.ToString("dd.MM.yyyy", Ru)}",
            $"Формат: {post.Format}",
            $"Цель: {post.Goal}",
            $"Тема: {post.Topic}",
            $"Кодовое слово: {post.CodeWord}",
        };
        if (post.Segment is { } segment)
        {
            card.Add($"Сегмент: {segment}");
        }

        if (post.Offer is { } offer)
        {
            card.Add($"Оффер: {offer}");
        }

        if (post.ProductId is { } productId
            && await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => new { p.Name, p.Variant, p.Price }).SingleOrDefaultAsync(ct) is { } product)
        {
            card.Add($"Товар: {product.Name}{(product.Variant is { } v ? $", {v}" : string.Empty)} — {product.Price.ToString("#,0", Ru)} ₸");
        }

        var context = new PostDraftContext(sheet.BusinessName, sheet.Lines, sheet.HasActivePromotions, await PastResultsAsync(ct), card, post.CodeWord);
        var outcome = await ai.RunAsync(
            "content_draft",
            ContentPlanAgent.DraftMessages(context),
            output => ContentPlanAgent.CheckDraft(output, context),
            (previous, errors) => ContentPlanAgent.DraftRetryMessages(context, previous, errors),
            ct);

        if (outcome.Value is { } text)
        {
            var before = Snapshot(post);
            post.AiDraft = text;
            post.Status = PostWorkflow.DraftStatus(post);
            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.Agent,
                Action = "post.ai_drafted",
                ObjectType = ObjectType,
                ObjectId = post.Id,
                AiProposalJson = JsonSerializer.Serialize(new { text }, AuditJson),
                BeforeJson = JsonSerializer.Serialize(before, AuditJson),
                AfterJson = JsonSerializer.Serialize(new { requestedBy = userId }, AuditJson),
            });
        }

        await db.SaveChangesAsync(ct);
        return new PostAiResponse(await ToResponseAsync(post, ct), outcome.Failure);
    }

    /// <summary>Кодовое слово свободно, товар и повторяемая публикация есть в бизнесе.</summary>
    private async Task<OperationError?> CheckAsync(Post post, PostRequest request, CancellationToken ct)
    {
        var code = CodeWords.Normalize(request.CodeWord);
        if (await db.Posts.AnyAsync(p => p.CodeWord == code && p.Id != post.Id, ct))
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.CodeWordTaken,
                $"Кодовое слово {code} уже есть у другой публикации. Придумайте другое, чтобы заявки не перепутались",
                new Dictionary<string, string[]> { ["codeWord"] = [$"Слово {code} уже занято"] });
        }

        if (request.ProductId is { } productId && !await db.Products.AnyAsync(p => p.Id == productId, ct))
        {
            return OperationError.Invalid("productId", "Такого товара нет в каталоге");
        }

        if (request.RepeatOfPostId is { } repeatId && (repeatId == post.Id || !await db.Posts.AnyAsync(p => p.Id == repeatId, ct)))
        {
            return OperationError.Invalid("repeatOfPostId", "Повторять можно только другую публикацию этого бизнеса");
        }

        return null;
    }

    private static void Apply(Post post, PostRequest request)
    {
        post.PublishOn = request.PublishOn;
        post.Format = request.Format;
        post.Goal = request.Goal;
        post.Segment = Blank(request.Segment);
        post.Offer = Blank(request.Offer);
        post.CodeWord = CodeWords.Normalize(request.CodeWord);
        post.Topic = request.Topic.Trim();
        post.ProductId = request.ProductId;
        post.RepeatOfPostId = request.RepeatOfPostId;
        post.FinalText = Blank(request.FinalText);
    }

    /// <summary>Прошлые опубликованные публикации с результатами — только факты из базы, без расчётов.</summary>
    private async Task<IReadOnlyList<string>> PastResultsAsync(CancellationToken ct)
    {
        var published = await db.Posts.AsNoTracking()
            .Where(p => p.Status == PostStatus.Published)
            .OrderByDescending(p => p.PublishOn)
            .Take(MaxPastResults)
            .ToListAsync(ct);
        if (published.Count == 0)
        {
            return [];
        }

        var stats = await StatsAsync(published.Select(p => p.Id).ToList(), published.Select(p => p.CodeWord).ToList(), ct);
        return published.Select(p =>
        {
            var s = stats.Get(p);
            return $"{p.PublishOn.ToString("dd.MM.yyyy", Ru)}, {p.Format}, тема «{p.Topic}», сегмент «{p.Segment ?? "не указан"}», оффер «{p.Offer ?? "не указан"}»: "
                + $"заявок {s.Leads}, продаж {s.Sales}, расходы {s.Spend.ToString("#,0", Ru)} ₸";
        }).ToList();
    }

    private sealed record PostStats(long Spend, int Leads, int Sales);

    private sealed class StatsLookup(
        IReadOnlyDictionary<Guid, long> spend,
        IReadOnlyDictionary<string, int> leads,
        IReadOnlyDictionary<string, int> sales)
    {
        public PostStats Get(Post post) => new(
            spend.GetValueOrDefault(post.Id),
            leads.GetValueOrDefault(post.CodeWord),
            sales.GetValueOrDefault(post.CodeWord));
    }

    /// <summary>Расходы на публикацию, заявки и продажи по её кодовому слову.</summary>
    private async Task<StatsLookup> StatsAsync(IReadOnlyList<Guid> ids, IReadOnlyList<string> codes, CancellationToken ct)
    {
        var spend = await db.Expenses.AsNoTracking()
            .Where(e => e.PostId != null && ids.Contains(e.PostId.Value))
            .GroupBy(e => e.PostId!.Value)
            .Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        var leads = await db.Leads.AsNoTracking()
            .Where(l => l.PromoCode != null && codes.Contains(l.PromoCode))
            .GroupBy(l => l.PromoCode!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var sales = await db.Sales.AsNoTracking()
            .Join(db.Leads.Where(l => l.PromoCode != null && codes.Contains(l.PromoCode)), s => s.LeadId, l => l.Id, (s, l) => l.PromoCode!)
            .GroupBy(code => code)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return new StatsLookup(spend, leads, sales);
    }

    private async Task<PostResponse> ToResponseAsync(Post post, CancellationToken ct) => (await ToResponsesAsync([post], ct))[0];

    private async Task<IReadOnlyList<PostResponse>> ToResponsesAsync(List<Post> posts, CancellationToken ct)
    {
        if (posts.Count == 0)
        {
            return [];
        }

        var ids = posts.Select(p => p.Id).ToList();
        var stats = await StatsAsync(ids, posts.Select(p => p.CodeWord).ToList(), ct);

        var productIds = posts.Where(p => p.ProductId != null).Select(p => p.ProductId!.Value).Distinct().ToList();
        var products = productIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Variant == null ? p.Name : p.Name + ", " + p.Variant, ct);

        var approverIds = posts.Where(p => p.ApprovedByUserId != null).Select(p => p.ApprovedByUserId!.Value).Distinct().ToList();
        var approvers = approverIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Users.AsNoTracking().Where(u => approverIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var metrics = (await db.PostMetrics.AsNoTracking().Where(m => ids.Contains(m.PostId)).ToListAsync(ct))
            .GroupBy(m => m.PostId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.SnapshotOn).ThenByDescending(m => m.CreatedAt).First());

        return posts.Select(p =>
        {
            var s = stats.Get(p);
            return new PostResponse(
                p.Id,
                p.PublishOn,
                p.Format,
                p.Segment,
                p.Offer,
                p.Goal,
                p.CodeWord,
                p.Topic,
                p.ProductId,
                p.ProductId is { } productId ? products.GetValueOrDefault(productId) : null,
                p.RepeatOfPostId,
                p.AiDraft,
                p.FinalText,
                p.Status,
                p.Link,
                p.IsAiGenerated,
                p.ApprovedByUserId is { } approver ? approvers.GetValueOrDefault(approver) : null,
                p.ApprovedAt,
                p.PublishedAt,
                s.Spend,
                s.Leads,
                s.Sales,
                metrics.TryGetValue(p.Id, out var m)
                    ? new PostMetricResponse(m.Id, m.SnapshotOn, m.Views, m.Reach, m.SkipRate3s, m.AverageWatchSeconds, m.Likes, m.Comments, m.Saves, m.Shares, m.Source)
                    : null,
                p.UpdatedAt);
        }).ToList();
    }

    private static OperationError InvalidStatus(string message) =>
        new(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, message);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static object Snapshot(Post p) => new
    {
        p.PublishOn,
        p.Format,
        p.Goal,
        p.Segment,
        p.Offer,
        p.CodeWord,
        p.Topic,
        p.ProductId,
        p.RepeatOfPostId,
        p.AiDraft,
        p.FinalText,
        p.Status,
        p.Link,
        p.ApprovedByUserId,
        p.ApprovedAt,
        p.PublishedAt,
    };

    private void Audit(string action, Post post, Guid userId, object? before) =>
        db.AuditLog.Add(Entry(action, post, userId, before, Snapshot(post)));

    private static AuditLogEntry Entry(string action, Post post, Guid userId, object? before, object? after) => new()
    {
        ActorType = AuditActorType.User,
        ActorUserId = userId,
        Action = action,
        ObjectType = ObjectType,
        ObjectId = post.Id,
        BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
        AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
    };
}
