using System.Text.Json;
using Bagdar.Api.Analyses;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Members;

namespace Bagdar.Api.Contracts;

/// <summary>Запуск инструмента. PreviousId — пересчёт существующего анализа новой версией.</summary>
public sealed record RunAnalysisRequest(AnalysisTool Tool, JsonElement Parameters, Guid? PreviousId);

public sealed record RequestChangesRequest(string Comment);

public sealed record ApproveAnalysisRequest(ReviewChecklist Checklist, string? Comment);

public sealed record ApprovalResponse(
    Guid UserId,
    string UserName,
    BusinessRole Role,
    DateTimeOffset ApprovedAt,
    int Version,
    ReviewChecklist Checklist,
    string? Comment);

/// <summary>
/// Версия результата. IsDraft — экран и предпросмотр помечаются «Черновик» (HR-5.1.6).
/// IsCurrent — версия последняя и данные не менялись с расчёта.
/// </summary>
public sealed record AnalysisResponse(
    Guid Id,
    Guid SeriesId,
    int Version,
    AnalysisTool Tool,
    AnalysisStatus Status,
    bool IsDraft,
    bool IsCurrent,
    string InputHash,
    string FormulaVersion,
    JsonElement Parameters,
    IReadOnlyList<AnalysisSource> Sources,
    AnalysisOutput Output,
    AnalysisExplanation? Explanation,
    string? ReviewComment,
    ApprovalResponse? Approval,
    DateTimeOffset CreatedAt);

public sealed record ReviewQueueItem(Guid Id, AnalysisTool Tool, int Version, AnalysisStatus Status, DateTimeOffset CreatedAt);

/// <summary>Очередь проверки (экран 12): анализы на проверке и действия агента на подтверждение (5.1, 5.2).</summary>
public sealed record ReviewQueueResponse(IReadOnlyList<ReviewQueueItem> Analyses, IReadOnlyList<ActionResponse> Actions);
