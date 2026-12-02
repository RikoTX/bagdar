using Bagdar.Domain.Common;

namespace Bagdar.Domain.Members;

/// <summary>
/// Связь пользователя и бизнеса с ролью (ROLE-04).
/// В первой версии пользователь состоит ровно в одном бизнесе.
/// </summary>
public sealed class Membership : BusinessEntity
{
    public Guid UserId { get; set; }

    public BusinessRole Role { get; set; }
}
