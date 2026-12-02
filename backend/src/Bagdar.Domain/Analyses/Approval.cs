using Bagdar.Domain.Common;
using Bagdar.Domain.Members;

namespace Bagdar.Domain.Analyses;

/// <summary>
/// Подтверждение конкретной версии результата (9.3, approvals): кто, роль, когда (<see cref="Entity.CreatedAt"/>),
/// отметки чек-листа и комментарий.
/// </summary>
public sealed class Approval : BusinessEntity
{
    public Guid AnalysisResultId { get; set; }

    public int Version { get; set; }

    public Guid UserId { get; set; }

    public BusinessRole Role { get; set; }

    public bool PeriodCorrect { get; set; }

    public bool TotalsMatchSource { get; set; }

    public bool NoDuplicatesOrGaps { get; set; }

    public bool AssumptionsRecorded { get; set; }

    public bool ConclusionsFollowFromNumbers { get; set; }

    public string? Comment { get; set; }
}
