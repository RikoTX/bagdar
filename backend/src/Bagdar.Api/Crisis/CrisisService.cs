using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Crisis;

/// <summary>
/// Кризисный центр (6.13): инциденты, уровень с утверждением, 10 шагов со сроками, заявления по шаблонам.
/// Заявление — action_request crisis_statement: утверждает только владелец, сервер проверяет поля и смешение стратегий,
/// и ничего не публикует сам (FR-1306, FR-1307).
/// </summary>
public sealed class CrisisService(
    BagdarDbContext db,
    InboxNotifier notifier,
    TimeProvider timeProvider,
    IOptions<RegionOptions> region)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public static CrisisGuideResponse Guide() =>
        new(CrisisRules.Steps, CrisisRules.Levels, CrisisRules.Strategies, CrisisRules.Templates);

    /// <summary>Журнал репутации (FR-1309): все инциденты, новые сверху.</summary>
    public async Task<IReadOnlyList<IncidentListItemResponse>> ListAsync(CancellationToken ct)
    {
        var incidents = await db.Incidents.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(500).ToListAsync(ct);
        var ids = incidents.Select(i => i.Id).ToList();
        var steps = (await db.IncidentSteps.AsNoTracking().Where(s => ids.Contains(s.IncidentId)).ToListAsync(ct))
            .ToLookup(s => s.IncidentId);
        var names = await UserNamesAsync(incidents.Where(i => i.ResponsibleUserId is not null).Select(i => i.ResponsibleUserId!.Value), ct);

        return incidents.Select(i =>
        {
            var own = steps[i.Id].ToList();
            var next = i.Status == IncidentStatus.Open
                ? own.Where(s => s.Status != IncidentStepStatus.Done && s.DueAt is not null).OrderBy(s => s.DueAt).FirstOrDefault()
                : null;
            return new IncidentListItemResponse(
                i.Id,
                i.Title,
                i.Status,
                i.Level,
                i.SuggestedLevel,
                i.FaultType,
                i.ResponsibleUserId,
                i.ResponsibleUserId is { } r ? names.GetValueOrDefault(r) : null,
                i.ProposedByAgent,
                i.DataBreach,
                own.Count(s => s.Status == IncidentStepStatus.Done),
                next?.DueAt,
                next?.Number,
                i.CreatedAt,
                i.OpenedAt,
                i.ClosedAt);
        }).ToList();
    }

    public async Task<OperationResult<IncidentResponse>> GetAsync(Guid id, CancellationToken ct)
    {
        var incident = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        return incident is null ? NotFound() : await ToResponseAsync(incident, ct);
    }

    /// <summary>
    /// Помощь агента по инциденту без ИИ (FR-1302, FR-1303): уровень и вина по фактам, подсказки к шагам,
    /// пострадавшие с личными текстами и счётчики репутации. Продавец видит в списке пострадавших
    /// только свои и свободные диалоги, как во «Входящих».
    /// </summary>
    public async Task<OperationResult<IncidentAssistResponse>> AssistAsync(Guid id, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var incident = await db.Incidents.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null)
        {
            return NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone()).DateTime);
        var weekAgo = today.AddDays(-7);
        var campaigns = await db.Expenses.AsNoTracking()
            .Where(e => e.SpentOn >= weekAgo && e.Campaign != null)
            .Select(e => e.Campaign!)
            .Distinct()
            .OrderBy(c => c)
            .Take(10)
            .ToListAsync(ct);
        var plannedPosts = await db.Posts.AsNoTracking()
            .CountAsync(p => p.Status != PostStatus.Published && p.PublishOn >= today, ct);
        var steps = await db.IncidentSteps.AsNoTracking().Where(s => s.IncidentId == id).OrderBy(s => s.Number).ToListAsync(ct);

        return new IncidentAssistResponse(
            CrisisAssistant.Suggest(incident),
            CrisisAssistant.Steps(incident, steps, campaigns, plannedPosts),
            await AffectedAsync(incident, viewer, now, ct),
            await ReputationAsync(incident, now, ct),
            await db.Playbooks.AsNoTracking()
                .Where(p => p.Type == Domain.Playbooks.PlaybookType.Crisis && p.Status == Domain.Playbooks.PlaybookStatus.Active)
                .Select(p => new PlaybookItemsResponse(p.Version, p.Items))
                .SingleOrDefaultAsync(ct));
    }

    /// <summary>
    /// Пострадавшие (шаг 6): диалог, из которого предложен инцидент, и клиенты, которые жаловались
    /// начиная с суток до создания инцидента. Не больше 30, новые сверху.
    /// </summary>
    private async Task<IReadOnlyList<AffectedCustomerResponse>> AffectedAsync(Incident incident, InboxViewer viewer, DateTimeOffset now, CancellationToken ct)
    {
        var since = incident.CreatedAt.AddDays(-1);
        var visible = InboxVisibility.Visible(db.Conversations.AsNoTracking(), viewer);
        var recent = await db.Messages.AsNoTracking()
            .Where(m => m.Author == MessageAuthor.Customer && m.SentAt >= since && m.SentAt <= now)
            .Join(visible, m => m.ConversationId, c => c.Id, (m, c) => new { m.ConversationId, c.CustomerId, m.Text, m.SentAt })
            .OrderByDescending(m => m.SentAt)
            .Take(2000)
            .Select(m => new AffectedRow(m.ConversationId, m.CustomerId, m.Text, m.SentAt))
            .ToListAsync(ct);

        var rows = recent
            .Where(m => CrisisAssistant.IsComplaint(m.Text))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.First())
            .ToList();

        if (incident.ConversationId is { } source && rows.All(r => r.ConversationId != source))
        {
            var origin = await visible.Where(c => c.Id == source)
                .Select(c => new { c.Id, c.CustomerId, At = c.LastCustomerMessageAt ?? c.LastMessageAt })
                .SingleOrDefaultAsync(ct);
            if (origin is not null)
            {
                var text = await db.Messages.AsNoTracking()
                    .Where(m => m.ConversationId == source && m.Author == MessageAuthor.Customer)
                    .OrderByDescending(m => m.SentAt)
                    .Select(m => m.Text)
                    .FirstOrDefaultAsync(ct);
                rows.Insert(0, new AffectedRow(origin.Id, origin.CustomerId, text, origin.At));
            }
        }

        rows = [.. rows.Take(30)];
        var customerIds = rows.Select(r => r.CustomerId).Distinct().ToList();
        var names = await db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name ?? c.Phone ?? "клиент", ct);

        return rows.Select(r =>
        {
            var name = names.GetValueOrDefault(r.CustomerId, "клиент");
            return new AffectedCustomerResponse(r.ConversationId, name, r.Text, r.At, CrisisAssistant.PersonalText(incident, name));
        }).ToList();
    }

    /// <summary>
    /// Репутация (шаг 9): от открытия до 30 дней против такого же отрезка до открытия.
    /// У инцидента, который ещё не открыт, — null.
    /// </summary>
    private async Task<ReputationResponse?> ReputationAsync(Incident incident, DateTimeOffset now, CancellationToken ct)
    {
        if (incident.OpenedAt is not { } opened)
        {
            return null;
        }

        var to = opened.AddDays(30) < now ? opened.AddDays(30) : now;
        var beforeFrom = opened - (to - opened);
        var messages = (await db.Messages.AsNoTracking()
            .Where(m => m.SentAt >= beforeFrom && m.SentAt <= to)
            .Join(db.Conversations.AsNoTracking(), m => m.ConversationId, c => c.Id, (m, c) => new { m.ConversationId, c.CustomerId, m.Author, m.SentAt, m.Text })
            .OrderBy(m => m.SentAt)
            .Take(20000)
            .ToListAsync(ct))
            .Select(m => new ReputationMessage(m.ConversationId, m.CustomerId, m.Author == MessageAuthor.Customer, m.SentAt, m.Text))
            .ToList();

        var repeats = await db.Incidents.AsNoTracking()
            .CountAsync(i => i.Id != incident.Id && i.CreatedAt >= opened && i.CreatedAt <= to && i.Status != IncidentStatus.Dismissed, ct);
        return new ReputationResponse(
            opened,
            to,
            CrisisAssistant.Reputation([.. messages.Where(m => m.SentAt >= opened)]),
            CrisisAssistant.Reputation([.. messages.Where(m => m.SentAt < opened)]),
            repeats);
    }

    private sealed record AffectedRow(Guid ConversationId, Guid CustomerId, string? Text, DateTimeOffset At);

    /// <summary>
    /// Открыть инцидент вручную (FR-1301): сразу в работе, шаги со сроками от текущего момента.
    /// Уровень, указанный владельцем, считается утверждённым; указанный другим — только предложением.
    /// </summary>
    public async Task<OperationResult<IncidentResponse>> CreateAsync(CreateIncidentRequest request, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(viewer);
        var now = timeProvider.GetUtcNow();
        var incident = new Incident
        {
            Title = request.Title.Trim(),
            What = Clean(request.What),
            Status = IncidentStatus.Open,
            OpenedAt = now,
            CreatedByUserId = viewer.UserId,
        };

        if (request.Level is { } level)
        {
            if (CrisisRules.MayApprove(viewer.Role))
            {
                incident.Level = level;
                incident.LevelApprovedByUserId = viewer.UserId;
                incident.LevelApprovedAt = now;
            }
            else
            {
                incident.SuggestedLevel = level;
                incident.SuggestedLevelReason = "Указан при открытии, ждёт утверждения владельцем";
            }
        }

        db.Incidents.Add(incident);
        AddSteps(incident, now);
        Audit("incident.opened", incident.Id, viewer, null, new { incident.Title, incident.Level, incident.SuggestedLevel });
        await db.SaveChangesAsync(ct);
        await notifier.IncidentUpdatedAsync(incident.BusinessId, incident.Id, ct);
        return await ToResponseAsync(incident, ct);
    }

    /// <summary>
    /// Изменить карточку: факты, тип вины, ответственный, утечка данных (FR-1308), статус.
    /// Уровень утверждает только владелец (FR-1302). Предложенный агентом инцидент открывают или отклоняют.
    /// </summary>
    public async Task<OperationResult<IncidentResponse>> UpdateAsync(Guid id, UpdateIncidentRequest request, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(viewer);
        var incident = await db.Incidents.SingleOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null)
        {
            return NotFound();
        }

        if (request.Level is { } level && level != incident.Level && !CrisisRules.MayApprove(viewer.Role))
        {
            return new OperationError(StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Уровень инцидента утверждает только владелец");
        }

        if (request.ResponsibleUserId is { } responsible && responsible != incident.ResponsibleUserId
            && !await db.Memberships.AnyAsync(m => m.UserId == responsible, ct))
        {
            return OperationError.Invalid(nameof(request.ResponsibleUserId), "Ответственный должен быть в команде бизнеса");
        }

        var now = timeProvider.GetUtcNow();
        var before = new { incident.Status, incident.Level, incident.FaultType, incident.ResponsibleUserId, incident.DataBreach };

        if (request.Status is { } status && status != incident.Status)
        {
            var allowed = (incident.Status, status) switch
            {
                (IncidentStatus.Proposed, IncidentStatus.Open) => true,
                (IncidentStatus.Proposed, IncidentStatus.Dismissed) => true,
                (IncidentStatus.Open, IncidentStatus.Closed) => true,
                (IncidentStatus.Closed, IncidentStatus.Open) => true,
                _ => false,
            };
            if (!allowed)
            {
                return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Такой переход статуса невозможен");
            }

            if (status == IncidentStatus.Open && incident.OpenedAt is null)
            {
                incident.OpenedAt = now;
                AddSteps(incident, now);
            }

            incident.ClosedAt = status is IncidentStatus.Closed or IncidentStatus.Dismissed ? now : null;
            incident.Status = status;
        }

        if (request.Level is { } approved && approved != incident.Level)
        {
            incident.Level = approved;
            incident.LevelApprovedByUserId = viewer.UserId;
            incident.LevelApprovedAt = now;
        }

        incident.Title = request.Title.Trim();
        incident.FaultType = request.FaultType;
        incident.What = Clean(request.What);
        incident.WhenText = Clean(request.WhenText);
        incident.Where = Clean(request.Where);
        incident.WhoAffected = Clean(request.WhoAffected);
        incident.Evidence = Clean(request.Evidence);
        incident.ActionsTaken = Clean(request.ActionsTaken);
        incident.Remedy = Clean(request.Remedy);
        incident.Measures = Clean(request.Measures);
        incident.Contact = Clean(request.Contact);
        incident.NextUpdateAt = request.NextUpdateAt;
        incident.ResponsibleUserId = request.ResponsibleUserId;

        // Утечка ПДн: срок уведомления органа считается с момента первой отметки (FR-1308)
        if (request.DataBreach && !incident.DataBreach)
        {
            incident.AuthorityNotifyDueAt = CrisisRules.AuthorityNotifyDueAt(now, Zone());
        }
        else if (!request.DataBreach)
        {
            incident.AuthorityNotifyDueAt = null;
            incident.AuthorityNotifiedAt = null;
        }

        incident.DataBreach = request.DataBreach;
        if (incident.DataBreach)
        {
            incident.AuthorityNotifiedAt = request.AuthorityNotified ? incident.AuthorityNotifiedAt ?? now : null;
        }

        var after = new { incident.Status, incident.Level, incident.FaultType, incident.ResponsibleUserId, incident.DataBreach };
        Audit(before.Level != after.Level ? "incident.level_approved" : "incident.updated", incident.Id, viewer, before, after);
        await db.SaveChangesAsync(ct);
        await notifier.IncidentUpdatedAsync(incident.BusinessId, incident.Id, ct);
        return await ToResponseAsync(incident, ct);
    }

    /// <summary>Шаг инцидента (FR-1303): статус, ответственный, заметки. Только у открытого инцидента.</summary>
    public async Task<OperationResult<IncidentResponse>> UpdateStepAsync(Guid id, int number, UpdateIncidentStepRequest request, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(viewer);
        var incident = await db.Incidents.SingleOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null)
        {
            return NotFound();
        }

        if (incident.Status != IncidentStatus.Open)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Шаги ведутся только у открытого инцидента");
        }

        var step = await db.IncidentSteps.SingleOrDefaultAsync(s => s.IncidentId == id && s.Number == number, ct);
        if (step is null)
        {
            return OperationError.NotFound("Шаг не найден");
        }

        if (request.ResponsibleUserId is { } responsible && responsible != step.ResponsibleUserId
            && !await db.Memberships.AnyAsync(m => m.UserId == responsible, ct))
        {
            return OperationError.Invalid(nameof(request.ResponsibleUserId), "Ответственный должен быть в команде бизнеса");
        }

        var before = new { step.Number, step.Status, step.ResponsibleUserId };
        if (request.Status == IncidentStepStatus.Done && step.Status != IncidentStepStatus.Done)
        {
            step.CompletedAt = timeProvider.GetUtcNow();
            step.CompletedByUserId = viewer.UserId;
        }
        else if (request.Status != IncidentStepStatus.Done)
        {
            step.CompletedAt = null;
            step.CompletedByUserId = null;
        }

        step.Status = request.Status;
        step.ResponsibleUserId = request.ResponsibleUserId;
        step.Notes = Clean(request.Notes);
        Audit("incident.step_updated", incident.Id, viewer, before, new { step.Number, step.Status, step.ResponsibleUserId });
        await db.SaveChangesAsync(ct);
        await notifier.IncidentUpdatedAsync(incident.BusinessId, incident.Id, ct);
        return await ToResponseAsync(incident, ct);
    }

    /// <summary>
    /// Черновик заявления по шаблону (FR-1305): поля заполняются только фактами из карточки,
    /// пустые остаются в скобках. Создаётся action_request в статусе proposed — ничего не отправляется.
    /// </summary>
    public async Task<OperationResult<StatementResponse>> DraftStatementAsync(Guid id, DraftStatementRequest request, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(viewer);
        var incident = await db.Incidents.SingleOrDefaultAsync(i => i.Id == id, ct);
        if (incident is null)
        {
            return NotFound();
        }

        if (incident.Status != IncidentStatus.Open)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Заявление готовится только для открытого инцидента");
        }

        var action = CrisisRules.ProposeStatement(incident, request.Template, Zone());
        db.ActionRequests.Add(action);
        Audit("action.proposed", incident.Id, viewer, null, new { actionId = action.Id, template = request.Template });
        await db.SaveChangesAsync(ct);
        await notifier.IncidentUpdatedAsync(incident.BusinessId, incident.Id, ct);
        return ToStatement(action, null);
    }

    /// <summary>Является ли действие кризисным заявлением: его утверждение идёт по своим правилам.</summary>
    public Task<bool> IsStatementAsync(Guid actionId, CancellationToken ct) =>
        db.ActionRequests.AnyAsync(a => a.Id == actionId && a.Type == ActionType.CrisisStatement, ct);

    /// <summary>Неутверждённые заявления для очереди подтверждения: их видит только владелец.</summary>
    public async Task<IReadOnlyList<ActionResponse>> PendingAsync(CancellationToken ct) =>
        await db.ActionRequests.AsNoTracking()
            .Where(a => a.Type == ActionType.CrisisStatement && a.Status == ActionStatus.Proposed)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new ActionResponse(a.Id, a.Type, a.Status, a.ConversationId, a.DraftText, a.FinalText, a.Reason, a.CreatedAt))
            .ToListAsync(ct);

    /// <summary>
    /// Утвердить заявление (FR-1306, AC-06, AC-07): только владелец; все поля в скобках заполнены;
    /// опровержение и извинение не смешаны. Статус approved — публикует человек сам, система ничего не отправляет.
    /// </summary>
    public async Task<OperationResult<ActionResponse>> ApproveStatementAsync(Guid actionId, string? editedText, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var found = await FindStatementAsync(actionId, viewer, ct);
        if (found.Error is { } error)
        {
            return error;
        }

        var action = found.Value!;
        var text = string.IsNullOrWhiteSpace(editedText) ? action.DraftText : editedText.Trim();
        var template = action.Template ?? throw new InvalidOperationException("У кризисного заявления нет шаблона");
        switch (CrisisRules.Check(template, text))
        {
            case StatementProblem.PlaceholderUnfilled:
                var fields = string.Join(", ", CrisisRules.UnfilledPlaceholders(text));
                return new OperationError(
                    StatusCodes.Status400BadRequest,
                    ProblemCodes.PlaceholderUnfilled,
                    $"Не заполнены поля: {fields}. Добавьте факты в карточку инцидента и подготовьте черновик заново");
            case StatementProblem.MixedStrategy:
                return new OperationError(
                    StatusCodes.Status400BadRequest,
                    ProblemCodes.StatementMixed,
                    "В заявлении смешаны опровержение и извинение. Выберите один шаблон по типу вины");
            case StatementProblem.Forbidden:
                return new OperationError(
                    StatusCodes.Status400BadRequest,
                    ProblemCodes.StatementForbidden,
                    $"В заявлении есть запрещённое: «{CrisisAssistant.ForbiddenPhrase(text)}». Нельзя писать фальшивые отзывы и удалять честную критику");
        }

        var now = timeProvider.GetUtcNow();
        action.Status = ActionStatus.Approved;
        action.FinalText = text;
        action.DecidedByUserId = viewer.UserId;
        action.DecidedAt = now;
        Audit(
            "action.approved",
            action.IncidentId ?? action.Id,
            viewer,
            new { actionId = action.Id, draft = action.DraftText },
            new { final = text, edited = text != action.DraftText, role = viewer.Role, published = false });
        await db.SaveChangesAsync(ct);
        if (action.IncidentId is { } incidentId)
        {
            await notifier.IncidentUpdatedAsync(action.BusinessId, incidentId, ct);
        }

        return ToAction(action);
    }

    public async Task<OperationResult<ActionResponse>> RejectStatementAsync(Guid actionId, InboxViewer viewer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var found = await FindStatementAsync(actionId, viewer, ct);
        if (found.Error is { } error)
        {
            return error;
        }

        var action = found.Value!;
        action.Status = ActionStatus.Rejected;
        action.DecidedByUserId = viewer.UserId;
        action.DecidedAt = timeProvider.GetUtcNow();
        Audit("action.rejected", action.IncidentId ?? action.Id, viewer, new { actionId = action.Id, draft = action.DraftText }, new { role = viewer.Role });
        await db.SaveChangesAsync(ct);
        if (action.IncidentId is { } incidentId)
        {
            await notifier.IncidentUpdatedAsync(action.BusinessId, incidentId, ct);
        }

        return ToAction(action);
    }

    private async Task<OperationResult<ActionRequest>> FindStatementAsync(Guid actionId, InboxViewer viewer, CancellationToken ct)
    {
        var action = await db.ActionRequests.SingleOrDefaultAsync(a => a.Id == actionId && a.Type == ActionType.CrisisStatement, ct);
        if (action is null)
        {
            return OperationError.NotFound("Заявление не найдено");
        }

        // Кризисное заявление утверждает только владелец, на любом этапе самостоятельности (таблица 5.2)
        if (!CrisisRules.MayApprove(viewer.Role))
        {
            return new OperationError(StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Кризисное заявление утверждает только владелец");
        }

        if (action.Status != ActionStatus.Proposed)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Заявление уже утверждено или отклонено");
        }

        return action;
    }

    private void AddSteps(Incident incident, DateTimeOffset openedAt)
    {
        foreach (var definition in CrisisRules.Steps)
        {
            db.IncidentSteps.Add(new IncidentStep
            {
                IncidentId = incident.Id,
                Number = definition.Number,
                DueAt = CrisisRules.StepDueAt(definition.Number, openedAt),
                ResponsibleUserId = incident.ResponsibleUserId,
                Status = IncidentStepStatus.Pending,
            });
        }
    }

    private async Task<IncidentResponse> ToResponseAsync(Incident incident, CancellationToken ct)
    {
        var steps = await db.IncidentSteps.AsNoTracking().Where(s => s.IncidentId == incident.Id).OrderBy(s => s.Number).ToListAsync(ct);
        var statements = await db.ActionRequests.AsNoTracking()
            .Where(a => a.IncidentId == incident.Id && a.Type == ActionType.CrisisStatement)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        var userIds = steps.SelectMany(s => new[] { s.ResponsibleUserId, s.CompletedByUserId })
            .Concat(statements.Select(a => a.DecidedByUserId))
            .Append(incident.ResponsibleUserId)
            .Append(incident.LevelApprovedByUserId)
            .Where(u => u is not null)
            .Select(u => u!.Value);
        var names = await UserNamesAsync(userIds, ct);
        string? Name(Guid? userId) => userId is { } u ? names.GetValueOrDefault(u) : null;

        return new IncidentResponse(
            incident.Id,
            incident.Title,
            incident.Status,
            incident.SuggestedLevel,
            incident.SuggestedLevelReason,
            incident.Level,
            Name(incident.LevelApprovedByUserId),
            incident.LevelApprovedAt,
            incident.FaultType,
            incident.What,
            incident.WhenText,
            incident.Where,
            incident.WhoAffected,
            incident.Evidence,
            incident.ActionsTaken,
            incident.Remedy,
            incident.Measures,
            incident.Contact,
            incident.NextUpdateAt,
            incident.ResponsibleUserId,
            Name(incident.ResponsibleUserId),
            incident.DataBreach,
            incident.AuthorityNotifyDueAt,
            incident.AuthorityNotifiedAt,
            incident.ConversationId,
            incident.ProposedByAgent,
            incident.CreatedAt,
            incident.OpenedAt,
            incident.ClosedAt,
            steps.Select(s =>
            {
                var definition = CrisisRules.Steps.Single(d => d.Number == s.Number);
                return new IncidentStepResponse(
                    s.Number,
                    definition.Title,
                    definition.DueText,
                    definition.AgentRole,
                    s.DueAt,
                    s.ResponsibleUserId,
                    Name(s.ResponsibleUserId),
                    s.Status,
                    s.Notes,
                    s.CompletedAt,
                    Name(s.CompletedByUserId));
            }).ToList(),
            statements.Select(a => ToStatement(a, Name(a.DecidedByUserId))).ToList());
    }

    private static StatementResponse ToStatement(ActionRequest a, string? decidedBy) =>
        new(
            a.Id,
            a.Template ?? StatementTemplate.UnderReview,
            a.Status,
            a.DraftText,
            a.FinalText,
            CrisisRules.UnfilledPlaceholders(a.FinalText ?? a.DraftText),
            decidedBy,
            a.DecidedAt,
            a.CreatedAt);

    private static ActionResponse ToAction(ActionRequest a) =>
        new(a.Id, a.Type, a.Status, a.ConversationId, a.DraftText, a.FinalText, a.Reason, a.CreatedAt);

    private async Task<Dictionary<Guid, string>> UserNamesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0
            ? []
            : await db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
    }

    private TimeZoneInfo Zone() => TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);

    private void Audit(string action, Guid incidentId, InboxViewer viewer, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = viewer.UserId,
            Action = action,
            ObjectType = "incident",
            ObjectId = incidentId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
        });

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OperationError NotFound() => OperationError.NotFound("Инцидент не найден");
}
