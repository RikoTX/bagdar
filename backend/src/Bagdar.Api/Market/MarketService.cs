using System.Text.Json;
using Bagdar.Agent.Market;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Calc.Rules;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Market;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Market;

/// <summary>
/// Конкуренты (6.7) и партнёры (6.8): ручной ввод с источником и датой у каждого значения, баллы партнёров,
/// решение по правилу 8.3 и черновик предложения от ИИ. Парсинга нет (FR-706). Каждое изменение — в журнал.
/// </summary>
public sealed class MarketService(BagdarDbContext db, AiJsonRunner ai, BusinessFacts facts)
{
    /// <summary>Сколько конкурентов можно сравнивать в одной таблице (FR-701).</summary>
    public const int MaxCompetitors = 10;

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    // ---------- Конкуренты ----------

    /// <summary>Таблица сравнения: сначала наш бизнес, потом конкуренты в порядке добавления.</summary>
    public async Task<IReadOnlyList<CompetitorResponse>> ListCompetitorsAsync(CancellationToken ct)
    {
        var rows = await db.Competitors.AsNoTracking().Include(c => c.Values)
            .OrderByDescending(c => c.IsSelf).ThenBy(c => c.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(ToResponse).ToList();
    }

    public async Task<OperationResult<CompetitorResponse>> CreateCompetitorAsync(CompetitorRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await db.Competitors.CountAsync(c => !c.IsSelf, ct) >= MaxCompetitors)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.LimitReached,
                $"В сравнении уже {MaxCompetitors} конкурентов. Удалите одного, чтобы добавить нового");
        }

        var competitor = new Competitor { Name = request.Name.Trim(), Account = Blank(request.Account) };
        ApplyValues(competitor, request.Values);
        db.Competitors.Add(competitor);
        Audit("competitor.created", "competitor", competitor.Id, userId, null, CompetitorAudit(competitor));
        await db.SaveChangesAsync(ct);
        return ToResponse(competitor);
    }

    public async Task<OperationResult<CompetitorResponse>> UpdateCompetitorAsync(Guid id, CompetitorRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var competitor = await db.Competitors.Include(c => c.Values).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competitor is null)
        {
            return CompetitorNotFound();
        }

        return await SaveCompetitorAsync(competitor, request, userId, ct);
    }

    /// <summary>Строка «наш бизнес»: создаётся при первом сохранении, название — из профиля, если не задано.</summary>
    public async Task<OperationResult<CompetitorResponse>> SaveSelfAsync(CompetitorRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var self = await db.Competitors.Include(c => c.Values).SingleOrDefaultAsync(c => c.IsSelf, ct);
        if (self is null)
        {
            self = new Competitor { Name = request.Name.Trim(), IsSelf = true };
            db.Competitors.Add(self);
        }

        return await SaveCompetitorAsync(self, request, userId, ct);
    }

    public async Task<OperationError?> DeleteCompetitorAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var competitor = await db.Competitors.Include(c => c.Values).SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competitor is null)
        {
            return CompetitorNotFound();
        }

        db.Competitors.Remove(competitor);
        Audit("competitor.deleted", "competitor", competitor.Id, userId, CompetitorAudit(competitor), null);
        await db.SaveChangesAsync(ct);
        return null;
    }

    private async Task<OperationResult<CompetitorResponse>> SaveCompetitorAsync(Competitor competitor, CompetitorRequest request, Guid userId, CancellationToken ct)
    {
        var isNew = db.Entry(competitor).State == EntityState.Added;
        var before = isNew ? null : CompetitorAudit(competitor);
        competitor.Name = request.Name.Trim();
        competitor.Account = Blank(request.Account);
        ApplyValues(competitor, request.Values);
        Audit(isNew ? "competitor.created" : "competitor.updated", "competitor", competitor.Id, userId, before, CompetitorAudit(competitor));
        await db.SaveChangesAsync(ct);
        return ToResponse(competitor);
    }

    /// <summary>Заменить значения: новые критерии добавить, изменённые обновить, отсутствующие удалить.</summary>
    private void ApplyValues(Competitor competitor, IReadOnlyList<CompetitorValueDto> values)
    {
        var numeric = CompetitorRequestValidator.Numeric;
        foreach (var stale in competitor.Values.Where(v => values.All(x => x.Criterion != v.Criterion)).ToList())
        {
            competitor.Values.Remove(stale);
            db.CompetitorValues.Remove(stale);
        }

        foreach (var dto in values)
        {
            var value = competitor.Values.FirstOrDefault(v => v.Criterion == dto.Criterion);
            if (value is null)
            {
                value = new CompetitorValue { CompetitorId = competitor.Id, Criterion = dto.Criterion };
                competitor.Values.Add(value);
            }

            value.Number = numeric.Contains(dto.Criterion) ? dto.Number : null;
            value.Text = numeric.Contains(dto.Criterion) ? null : dto.Text?.Trim();
            value.Source = dto.Source;
            value.CheckedOn = dto.CheckedOn;
        }
    }

    // ---------- Партнёры ----------

    public async Task<IReadOnlyList<PartnerResponse>> ListPartnersAsync(CancellationToken ct)
    {
        var partners = await db.Partners.AsNoTracking().OrderBy(p => p.CreatedAt).ToListAsync(ct);
        return partners.Select(ToResponse).ToList();
    }

    public async Task<PartnerResponse> CreatePartnerAsync(PartnerRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var partner = new Partner { Name = request.Name.Trim() };
        Apply(partner, request);
        db.Partners.Add(partner);
        Audit("partner.created", "partner", partner.Id, userId, null, PartnerAudit(partner));
        await db.SaveChangesAsync(ct);
        return ToResponse(partner);
    }

    public async Task<OperationResult<PartnerResponse>> UpdatePartnerAsync(Guid id, PartnerRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var partner = await db.Partners.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (partner is null)
        {
            return PartnerNotFound();
        }

        var before = PartnerAudit(partner);
        Apply(partner, request);
        if (db.Entry(partner).State == EntityState.Modified)
        {
            Audit("partner.updated", "partner", partner.Id, userId, before, PartnerAudit(partner));
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(partner);
    }

    public async Task<OperationError?> DeletePartnerAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var partner = await db.Partners.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (partner is null)
        {
            return PartnerNotFound();
        }

        db.Partners.Remove(partner);
        Audit("partner.deleted", "partner", partner.Id, userId, PartnerAudit(partner), null);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// ИИ предлагает оценку общей аудитории и пишет черновик предложения (FR-803, FR-804).
    /// Оценка специалиста не меняется: ИИ-оценка хранится рядом как подсказка.
    /// </summary>
    public async Task<OperationResult<PartnerAiResponse>> DraftWithAiAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var partner = await db.Partners.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (partner is null)
        {
            return PartnerNotFound();
        }

        var sheet = await facts.LoadAsync(30, ct);
        var partnerLines = new List<string> { $"Название: {partner.Name}" };
        if (partner.Niche is { } niche)
        {
            partnerLines.Add($"Чем занимается: {niche}");
        }

        if (partner.City is { } city)
        {
            partnerLines.Add($"Город: {city}");
        }

        if (partner.Account is { } account)
        {
            partnerLines.Add($"Аккаунт: {account}");
        }

        if (partner.Notes is { } notes)
        {
            partnerLines.Add($"Заметки специалиста: {notes}");
        }

        var context = new PartnerContext(sheet.BusinessName, sheet.Lines, sheet.HasActivePromotions, partnerLines);
        var outcome = await ai.RunAsync(
            "partner_proposal",
            PartnerProposalAgent.Messages(context),
            output => PartnerProposalAgent.Check(output, context),
            (previous, errors) => PartnerProposalAgent.RetryMessages(context, previous, errors),
            ct);

        if (outcome.Value is { } proposal)
        {
            partner.SharedAudienceSuggested = proposal.SharedAudience;
            partner.SharedAudienceReason = proposal.Reason;
            partner.ProposalDraft = proposal.ProposalText;
            if (partner.ProposalStatus == PartnerProposalStatus.None)
            {
                partner.ProposalStatus = PartnerProposalStatus.Drafted;
            }

            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.Agent,
                Action = "partner.proposal_drafted",
                ObjectType = "partner",
                ObjectId = partner.Id,
                AiProposalJson = JsonSerializer.Serialize(proposal, AuditJson),
                AfterJson = JsonSerializer.Serialize(new { requestedBy = userId }, AuditJson),
            });
        }

        await db.SaveChangesAsync(ct);
        return new PartnerAiResponse(ToResponse(partner), outcome.Failure);
    }

    /// <summary>Текст предложения человека и статус. Отправляет человек: система только записывает факт (FR-804).</summary>
    public async Task<OperationResult<PartnerResponse>> SaveProposalAsync(Guid id, PartnerProposalRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var partner = await db.Partners.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (partner is null)
        {
            return PartnerNotFound();
        }

        if (request.Status != PartnerProposalStatus.None && Evaluate(partner).Decision == PartnerDecision.Exclude)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus,
                "Прямой конкурент исключён из партнёров: предложение ему не готовим");
        }

        var before = PartnerAudit(partner);
        partner.ProposalText = Blank(request.Text);
        partner.ProposalStatus = request.Status;
        if (db.Entry(partner).State == EntityState.Modified)
        {
            Audit("partner.proposal_updated", "partner", partner.Id, userId, before, PartnerAudit(partner));
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(partner);
    }

    /// <summary>Итог по правилу 8.3: без оценки общей аудитории решения нет, кроме прямого конкурента.</summary>
    public static (int? Total, PartnerDecision? Decision) Evaluate(Partner p)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (p.SharedAudience is not { } shared)
        {
            return (null, p.NotCompetitor == 0 ? PartnerDecision.Exclude : null);
        }

        var evaluation = PartnerRules.Evaluate(new PartnerScores(shared, p.NotCompetitor, p.SameCity, p.Engagement, p.Reputation));
        return (evaluation.Total, evaluation.Decision);
    }

    private static void Apply(Partner partner, PartnerRequest request)
    {
        partner.Name = request.Name.Trim();
        partner.Account = Blank(request.Account);
        partner.Niche = Blank(request.Niche);
        partner.City = Blank(request.City);
        partner.SharedAudience = request.SharedAudience;
        partner.NotCompetitor = request.NotCompetitor;
        partner.SameCity = request.SameCity;
        partner.Engagement = request.Engagement;
        partner.Reputation = request.Reputation;
        partner.Notes = Blank(request.Notes);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void Audit(string action, string objectType, Guid objectId, Guid userId, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = objectType,
            ObjectId = objectId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
        });

    private static object CompetitorAudit(Competitor c) => new
    {
        c.Name,
        c.Account,
        c.IsSelf,
        values = c.Values.OrderBy(v => v.Criterion).Select(v => new { v.Criterion, v.Number, v.Text, v.Source, v.CheckedOn }).ToList(),
    };

    private static object PartnerAudit(Partner p) => new
    {
        p.Name,
        p.Account,
        p.Niche,
        p.City,
        p.SharedAudience,
        p.NotCompetitor,
        p.SameCity,
        p.Engagement,
        p.Reputation,
        p.ProposalStatus,
        p.ProposalText,
    };

    private static CompetitorResponse ToResponse(Competitor c) => new(
        c.Id,
        c.Name,
        c.Account,
        c.IsSelf,
        c.Values.OrderBy(v => v.Criterion).Select(v => new CompetitorValueDto(v.Criterion, v.Number, v.Text, v.Source, v.CheckedOn)).ToList(),
        c.UpdatedAt);

    private static PartnerResponse ToResponse(Partner p)
    {
        var (total, decision) = Evaluate(p);
        return new PartnerResponse(
            p.Id, p.Name, p.Account, p.Niche, p.City, p.SharedAudience, p.SharedAudienceSuggested, p.SharedAudienceReason,
            p.NotCompetitor, p.SameCity, p.Engagement, p.Reputation, p.Notes, total, decision,
            p.ProposalStatus, p.ProposalDraft, p.ProposalText, p.UpdatedAt);
    }

    private static OperationError CompetitorNotFound() => OperationError.NotFound("Конкурент не найден");

    private static OperationError PartnerNotFound() => OperationError.NotFound("Партнёр не найден");
}
