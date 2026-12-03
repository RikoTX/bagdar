using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Playbooks;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Playbooks;

/// <summary>
/// Инструкции продаж и кризиса с версиями (9.4, 7.6, API-PLAYBOOKS). Версия не меняется после создания:
/// правка — новая версия. Предлагают владелец и маркетолог, активирует только владелец; активна одна версия каждого вида.
/// Каждое предложение и активация пишутся в журнал (NFR-11).
/// </summary>
public sealed class PlaybooksService(BagdarDbContext db, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<PlaybookListResponse> ListAsync(PlaybookType type, CancellationToken ct)
    {
        var versions = await db.Playbooks.AsNoTracking()
            .Where(p => p.Type == type)
            .OrderByDescending(p => p.Version)
            .ToListAsync(ct);
        var names = await NamesAsync(versions.SelectMany(v => new[] { v.ProposedByUserId, v.ActivatedByUserId }), ct);
        return new PlaybookListResponse(type, versions.Select(v => ToResponse(v, names)).ToList(), PlaybookDefaults.Items(type));
    }

    /// <summary>Действующая версия вида или null, если владелец ещё ничего не утвердил.</summary>
    public Task<Playbook?> ActiveAsync(PlaybookType type, CancellationToken ct) =>
        db.Playbooks.AsNoTracking().SingleOrDefaultAsync(p => p.Type == type && p.Status == PlaybookStatus.Active, ct);

    public async Task<PlaybookResponse> CreateAsync(CreatePlaybookRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var last = await db.Playbooks.Where(p => p.Type == request.Type).MaxAsync(p => (int?)p.Version, ct) ?? 0;
        var playbook = new Playbook
        {
            Type = request.Type,
            Version = last + 1,
            Items = [.. request.Items.Select(i => i.Trim())],
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            Status = PlaybookStatus.Proposed,
            ProposedByUserId = userId,
        };
        db.Playbooks.Add(playbook);
        Audit("playbook.proposed", playbook.Id, userId, null, new { playbook.Type, playbook.Version, items = playbook.Items.Count, playbook.Note });
        await db.SaveChangesAsync(ct);
        return ToResponse(playbook, await NamesAsync([userId], ct));
    }

    /// <summary>
    /// Утвердить версию (только владелец — проверяет политика): она становится действующей, прежняя — архивной.
    /// Можно вернуть и старую версию.
    /// </summary>
    public async Task<OperationResult<PlaybookResponse>> ActivateAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var playbook = await db.Playbooks.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (playbook is null)
        {
            return OperationError.NotFound("Инструкция не найдена");
        }

        if (playbook.Status == PlaybookStatus.Active)
        {
            return new OperationError(StatusCodes.Status409Conflict, ProblemCodes.InvalidStatus, "Эта версия уже действует");
        }

        var previous = await db.Playbooks.SingleOrDefaultAsync(p => p.Type == playbook.Type && p.Status == PlaybookStatus.Active, ct);
        if (previous is not null)
        {
            previous.Status = PlaybookStatus.Archived;
        }

        playbook.Status = PlaybookStatus.Active;
        playbook.ActivatedByUserId = userId;
        playbook.ActivatedAt = timeProvider.GetUtcNow();
        Audit("playbook.activated", playbook.Id, userId, new { activeVersion = previous?.Version }, new { playbook.Type, playbook.Version });

        // Архивация прежней и активация новой — одно сохранение, то есть одна транзакция
        await db.SaveChangesAsync(ct);

        return ToResponse(playbook, await NamesAsync([playbook.ProposedByUserId, userId], ct));
    }

    private static PlaybookResponse ToResponse(Playbook p, Dictionary<Guid, string> names) =>
        new(
            p.Id,
            p.Type,
            p.Version,
            p.Items,
            p.Note,
            p.Status,
            p.ProposedByUserId is { } proposed ? names.GetValueOrDefault(proposed) : null,
            p.ActivatedByUserId is { } activated ? names.GetValueOrDefault(activated) : null,
            p.ActivatedAt,
            p.CreatedAt);

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var list = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return list.Count == 0 ? [] : await db.Users.AsNoTracking().Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
    }

    private void Audit(string action, Guid playbookId, Guid userId, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = "playbook",
            ObjectId = playbookId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = JsonSerializer.Serialize(after, AuditJson),
        });
}
