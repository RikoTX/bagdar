using Bagdar.Domain.Common;

namespace Bagdar.Domain.Audit;

/// <summary>
/// Запись журнала действий (9.4, NFR-11). Только добавление: изменить или удалить запись через приложение нельзя.
/// Время действия — <see cref="Entity.CreatedAt"/>.
/// </summary>
public sealed class AuditLogEntry : BusinessEntity
{
    public AuditActorType ActorType { get; set; }

    /// <summary>Пользователь, если действие совершил человек.</summary>
    public Guid? ActorUserId { get; set; }

    public required string Action { get; set; }

    public required string ObjectType { get; set; }

    public Guid? ObjectId { get; set; }

    /// <summary>Что предложил ИИ (JSON).</summary>
    public string? AiProposalJson { get; set; }

    /// <summary>Данные до изменения (JSON).</summary>
    public string? BeforeJson { get; set; }

    /// <summary>Данные после изменения (JSON).</summary>
    public string? AfterJson { get; set; }
}
