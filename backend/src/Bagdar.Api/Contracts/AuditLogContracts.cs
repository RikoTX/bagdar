using Bagdar.Domain.Audit;

namespace Bagdar.Api.Contracts;

public sealed record AuditLogEntryResponse(
    Guid Id,
    DateTimeOffset At,
    AuditActorType ActorType,
    Guid? ActorUserId,
    string? ActorName,
    string Action,
    string ObjectType,
    Guid? ObjectId,
    string? AiProposal,
    string? Before,
    string? After);

public sealed record AuditLogPageResponse(IReadOnlyList<AuditLogEntryResponse> Items, int Page, int PageSize, int Total);

/// <summary>Расход ИИ и сообщений за период (NFR-12).</summary>
public sealed record UsageResponse(
    DateOnly From,
    DateOnly To,
    int AiRequests,
    int AiRejected,
    long InputTokens,
    long OutputTokens,
    int MessagesSent,
    int MessagesFailed);
