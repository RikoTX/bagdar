using Bagdar.Domain.Common;

namespace Bagdar.Domain.Members;

/// <summary>
/// Приглашение в бизнес по одноразовой ссылке (раздел 3: пользователей добавляет владелец).
/// В базе хранится только хеш токена: ссылку видит лишь владелец в момент создания.
/// </summary>
public sealed class Invitation : BusinessEntity
{
    public required string Name { get; set; }

    public required string Email { get; set; }

    public BusinessRole Role { get; set; }

    /// <summary>SHA-256 от токена из ссылки, hex.</summary>
    public required string TokenHash { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public Guid CreatedByUserId { get; set; }

    public DateTimeOffset? AcceptedAt { get; set; }

    public Guid? AcceptedUserId { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Ссылку ещё можно использовать.</summary>
    public bool IsPending(DateTimeOffset now) => AcceptedAt is null && RevokedAt is null && ExpiresAt > now;
}
