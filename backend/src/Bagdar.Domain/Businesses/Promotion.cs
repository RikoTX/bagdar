using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Акция. Агент упоминает скидки только отсюда (9.1, 7.4).</summary>
public sealed class Promotion : BusinessEntity
{
    public required string Terms { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }
}
