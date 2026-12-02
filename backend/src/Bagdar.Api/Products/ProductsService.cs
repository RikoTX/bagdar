using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Products;

/// <summary>Каталог товаров и услуг (FR-102) и его импорт из CSV/Excel (FR-103).</summary>
public sealed class ProductsService(BagdarDbContext db)
{
    /// <summary>Максимальный размер файла каталога.</summary>
    public const long MaxFileBytes = 5 * 1024 * 1024;

    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<ProductResponse>> ListAsync(CancellationToken ct)
    {
        var products = await db.Products.AsNoTracking()
            .Where(p => p.Active)
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Variant)
            .ToListAsync(ct);
        return products.Select(ToResponse).ToList();
    }

    /// <summary>
    /// Импорт: товар с тем же названием и вариантом обновляется, новый создаётся, отсутствующие в файле не трогаются.
    /// Строки с ошибками пропускаются и возвращаются с номером строки.
    /// </summary>
    public async Task<OperationResult<ProductImportResponse>> ImportAsync(Stream content, string fileName, Guid userId, CancellationToken ct)
    {
        CatalogParseResult parsed;
        try
        {
            parsed = CatalogParser.Parse(CatalogFileReader.Read(content, fileName));
        }
        catch (CatalogFileException e)
        {
            return InvalidFile(e.Message);
        }

        var existing = await db.Products.ToListAsync(ct);
        var byKey = new Dictionary<string, Product>(StringComparer.Ordinal);
        foreach (var product in existing)
        {
            byKey.TryAdd(CatalogParser.ProductKey(product.Name, product.Variant), product);
        }

        var created = 0;
        var updated = 0;
        foreach (var row in parsed.Rows)
        {
            if (byKey.TryGetValue(CatalogParser.ProductKey(row.Name, row.Variant), out var product))
            {
                Apply(product, row);
                product.Active = true;
                updated++;
            }
            else
            {
                product = new Product { Name = row.Name, Variant = row.Variant, InStock = true };
                Apply(product, row);
                db.Products.Add(product);
                byKey[CatalogParser.ProductKey(row.Name, row.Variant)] = product;
                created++;
            }
        }

        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "products.imported",
            ObjectType = "product",
            AfterJson = JsonSerializer.Serialize(new { fileName, created, updated, skipped = parsed.Errors.Count }, AuditJson),
        });
        await db.SaveChangesAsync(ct);

        return new ProductImportResponse(
            created,
            updated,
            parsed.Errors.Count,
            parsed.Columns.Select(c => new ImportColumnResponse(FieldName(c.Key), c.Value)).ToList(),
            parsed.IgnoredColumns,
            parsed.Errors.Select(e => new ImportRowErrorResponse(e.RowNumber, e.Message)).ToList());
    }

    public static ProductResponse ToResponse(Product p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var margin = p.Price - p.DirectCost;
        decimal? percent = p.Price > 0 ? Math.Round(margin * 100m / p.Price, 1, MidpointRounding.AwayFromZero) : null;
        return new ProductResponse(p.Id, p.Name, p.Variant, p.Price, p.DirectCost, margin, percent, p.InStock, p.Description, p.UpdatedAt);
    }

    public static OperationError InvalidFile(string message) =>
        new(StatusCodes.Status400BadRequest, ProblemCodes.InvalidFile, message);

    private static void Apply(Product product, CatalogRow row)
    {
        product.Name = row.Name;
        product.Variant = row.Variant;
        product.Price = row.Price;
        if (row.DirectCost is { } cost)
        {
            product.DirectCost = cost;
        }

        if (row.InStock is { } inStock)
        {
            product.InStock = inStock;
        }

        if (row.Description is { } description)
        {
            product.Description = description;
        }
    }

    private static string FieldName(CatalogField field) => field switch
    {
        CatalogField.Name => "name",
        CatalogField.Variant => "variant",
        CatalogField.Price => "price",
        CatalogField.DirectCost => "directCost",
        CatalogField.InStock => "inStock",
        CatalogField.Description => "description",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
}
