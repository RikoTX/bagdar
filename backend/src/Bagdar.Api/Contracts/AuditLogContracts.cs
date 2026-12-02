using Bagdar.Domain.Audit;

namespace Bagdar.Api.Contracts;

public sealed record AuditLogEntryResponse(
    Guid Id,
    DateTimeOffset At,
    AuditActorType ActorType,
    Guid? ActorUserId,
    string Action,
    string ObjectType,
    Guid? ObjectId,
    string? AiProposal,
    string? Before,
    string? After);

public sealed record AuditLogPageResponse(IReadOnlyList<AuditLogEntryResponse> Items, int Page, int PageSize, int Total);
