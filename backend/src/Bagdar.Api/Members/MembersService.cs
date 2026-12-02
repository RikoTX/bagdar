using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Members;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Members;

/// <summary>Настройки приглашений (appsettings: Invitations).</summary>
public sealed class InvitationOptions
{
    public const string SectionName = "Invitations";

    /// <summary>Сколько часов действует ссылка приглашения.</summary>
    public int LifetimeHours { get; set; }
}

/// <summary>Принятое приглашение: новый пользователь, его бизнес и роль.</summary>
public sealed record AcceptedInvitation(AppUser User, Guid BusinessId, string BusinessName, BusinessRole Role);

/// <summary>
/// Команда бизнеса (раздел 3): добавлять, менять роль и удалять людей может только владелец.
/// Два способа добавить человека: владелец создаёт аккаунт с временным паролем или отправляет ссылку-приглашение.
/// </summary>
public sealed class MembersService(
    BagdarDbContext db,
    UserManager<AppUser> userManager,
    TimeProvider timeProvider,
    IOptions<InvitationOptions> invitationOptions)
{
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<MembersResponse> ListAsync(Guid currentUserId, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var members = await db.Memberships.AsNoTracking()
            .OrderBy(m => m.CreatedAt)
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new MemberResponse(
                u.Id, u.Name, u.Email!, m.Role, u.MustChangePassword, u.Id == currentUserId, m.CreatedAt))
            .ToListAsync(ct);

        var invitations = await db.Invitations.AsNoTracking()
            .Where(i => i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
            .OrderBy(i => i.CreatedAt)
            .Select(i => ToResponse(i))
            .ToListAsync(ct);

        return new MembersResponse(members, invitations);
    }

    /// <summary>Владелец создаёт аккаунт сам. Пароль временный: при первом входе его нужно сменить.</summary>
    public async Task<OperationResult<MemberResponse>> CreateAsync(CreateMemberRequest request, Guid ownerId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return EmailTaken();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = new AppUser { Name = request.Name.Trim(), Email = email, UserName = email, MustChangePassword = true };
        var created = await userManager.CreateAsync(user, request.TemporaryPassword);
        if (!created.Succeeded)
        {
            return IdentityFailed(created, nameof(CreateMemberRequest.TemporaryPassword));
        }

        var membership = new Membership { UserId = user.Id, Role = request.Role };
        db.Memberships.Add(membership);
        Audit("member.created", ownerId, user.Id, null, new { user.Email, role = request.Role, temporaryPassword = true });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new MemberResponse(user.Id, user.Name, email, request.Role, true, false, membership.CreatedAt);
    }

    /// <summary>Приглашение по ссылке. Прежние неиспользованные приглашения на этот email отзываются.</summary>
    public async Task<OperationResult<CreatedInvitationResponse>> InviteAsync(InviteMemberRequest request, Guid ownerId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return EmailTaken();
        }

        var now = timeProvider.GetUtcNow();
        var previous = await db.Invitations
            .Where(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var old in previous)
        {
            old.RevokedAt = now;
        }

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var invitation = new Invitation
        {
            Name = request.Name.Trim(),
            Email = email,
            Role = request.Role,
            TokenHash = HashToken(token),
            ExpiresAt = now.AddHours(invitationOptions.Value.LifetimeHours),
            CreatedByUserId = ownerId,
        };
        db.Invitations.Add(invitation);
        Audit("member.invited", ownerId, null, null, new { invitation.Email, role = invitation.Role, invitation.ExpiresAt });
        await db.SaveChangesAsync(ct);

        return new CreatedInvitationResponse(ToResponse(invitation), token);
    }

    public async Task<OperationResult<bool>> RevokeInvitationAsync(Guid invitationId, Guid ownerId, CancellationToken ct)
    {
        var invitation = await db.Invitations.FirstOrDefaultAsync(i => i.Id == invitationId, ct);
        if (invitation is null || !invitation.IsPending(timeProvider.GetUtcNow()))
        {
            return OperationError.NotFound("Приглашение не найдено или уже недействительно");
        }

        invitation.RevokedAt = timeProvider.GetUtcNow();
        Audit("invitation.revoked", ownerId, null, null, new { invitation.Email });
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Смена роли. Свою роль менять нельзя — так в бизнесе всегда остаётся владелец.</summary>
    public async Task<OperationResult<MemberResponse>> ChangeRoleAsync(Guid userId, BusinessRole role, Guid ownerId, CancellationToken ct)
    {
        if (userId == ownerId)
        {
            return SelfChange("Свою роль изменить нельзя");
        }

        var membership = await db.Memberships.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        var user = membership is null ? null : await userManager.FindByIdAsync(userId.ToString());
        if (membership is null || user is null)
        {
            return OperationError.NotFound("Пользователь не найден в команде");
        }

        var before = membership.Role;
        membership.Role = role;
        Audit("member.role_changed", ownerId, user.Id, new { role = before }, new { role });
        await db.SaveChangesAsync(ct);

        // Роль лежит в cookie-сессии: новая метка безопасности завершает старую сессию, при входе роль будет новой.
        await userManager.UpdateSecurityStampAsync(user);

        return new MemberResponse(user.Id, user.Name, user.Email!, role, user.MustChangePassword, false, membership.CreatedAt);
    }

    /// <summary>
    /// Удаление из команды: членство удаляется, аккаунт блокируется, сессии сразу перестают действовать.
    /// Сам пользователь не удаляется: на него ссылаются журнал и подтверждения.
    /// </summary>
    public async Task<OperationResult<bool>> RemoveAsync(Guid userId, Guid ownerId, CancellationToken ct)
    {
        if (userId == ownerId)
        {
            return SelfChange("Себя удалить из команды нельзя");
        }

        var membership = await db.Memberships.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        var user = membership is null ? null : await userManager.FindByIdAsync(userId.ToString());
        if (membership is null || user is null)
        {
            return OperationError.NotFound("Пользователь не найден в команде");
        }

        db.Memberships.Remove(membership);
        Audit("member.removed", ownerId, user.Id, new { user.Email, role = membership.Role }, null);
        await db.SaveChangesAsync(ct);

        await userManager.SetLockoutEnabledAsync(user, true);
        await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await userManager.UpdateSecurityStampAsync(user);
        return true;
    }

    /// <summary>Данные приглашения для страницы по ссылке. Доступно без входа.</summary>
    public async Task<OperationResult<InvitationPreviewResponse>> PreviewAsync(string token, CancellationToken ct)
    {
        var found = await FindPendingAsync(token, ct);
        if (found is null)
        {
            return InvitationInvalid();
        }

        var (invitation, businessName) = found.Value;
        return new InvitationPreviewResponse(businessName, invitation.Name, invitation.Email, invitation.Role, invitation.ExpiresAt);
    }

    /// <summary>Принять приглашение: создать пользователя с паролем, который он задал сам, и членство.</summary>
    public async Task<OperationResult<AcceptedInvitation>> AcceptAsync(string token, string password, CancellationToken ct)
    {
        var found = await FindPendingAsync(token, ct);
        if (found is null)
        {
            return InvitationInvalid();
        }

        var (invitation, businessName) = found.Value;
        if (await userManager.FindByEmailAsync(invitation.Email) is not null)
        {
            return EmailTaken();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = new AppUser { Name = invitation.Name, Email = invitation.Email, UserName = invitation.Email };
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return IdentityFailed(created, nameof(AcceptInvitationRequest.Password));
        }

        invitation.AcceptedAt = timeProvider.GetUtcNow();
        invitation.AcceptedUserId = user.Id;
        db.Memberships.Add(new Membership { BusinessId = invitation.BusinessId, UserId = user.Id, Role = invitation.Role });
        db.AuditLog.Add(new AuditLogEntry
        {
            BusinessId = invitation.BusinessId,
            ActorType = AuditActorType.User,
            ActorUserId = user.Id,
            Action = "invitation.accepted",
            ObjectType = "member",
            ObjectId = user.Id,
            AfterJson = JsonSerializer.Serialize(new { user.Email, role = invitation.Role }, AuditJson),
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new AcceptedInvitation(user, invitation.BusinessId, businessName, invitation.Role);
    }

    public static string HashToken(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static InvitationResponse ToResponse(Invitation i) =>
        new(i.Id, i.Name, i.Email, i.Role, i.ExpiresAt, i.CreatedAt);

    private static OperationError EmailTaken() =>
        new(StatusCodes.Status409Conflict, ProblemCodes.EmailTaken, "Пользователь с таким email уже зарегистрирован");

    private static OperationError SelfChange(string title) =>
        new(StatusCodes.Status409Conflict, ProblemCodes.SelfChangeForbidden, title);

    private static OperationError InvitationInvalid() =>
        new(StatusCodes.Status404NotFound, ProblemCodes.InvitationInvalid,
            "Приглашение не найдено, уже использовано, отозвано или срок его действия истёк");

    private static OperationError IdentityFailed(IdentityResult result, string field)
    {
        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return EmailTaken();
        }

        return new OperationError(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, "Данные запроса не прошли проверку",
            new Dictionary<string, string[]> { [field] = result.Errors.Select(e => e.Description).ToArray() });
    }

    /// <summary>Приглашение по токену без фильтра бизнеса: по ссылке приходит человек без сессии.</summary>
    private async Task<(Invitation Invitation, string BusinessName)?> FindPendingAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100)
        {
            return null;
        }

        var hash = HashToken(token);
        var invitation = await db.Invitations.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
        if (invitation is null || !invitation.IsPending(timeProvider.GetUtcNow()))
        {
            return null;
        }

        var businessName = await db.Businesses.IgnoreQueryFilters()
            .Where(b => b.Id == invitation.BusinessId)
            .Select(b => b.Name)
            .SingleAsync(ct);
        return (invitation, businessName);
    }

    private void Audit(string action, Guid actorId, Guid? objectId, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = actorId,
            Action = action,
            ObjectType = "member",
            ObjectId = objectId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
        });
}
