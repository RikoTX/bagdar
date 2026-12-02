using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Товар или услуга (9.1). Цены — в целых тенге.</summary>
public sealed class Product : BusinessEntity
{
    public required string Name { get; set; }

    public string? Variant { get; set; }

    public long Price { get; set; }

    public long DirectCost { get; set; }

    public bool InStock { get; set; }

    public string? Description { get; set; }

    public bool Active { get; set; } = true;
}
