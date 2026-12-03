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

    /// <summary>
    /// Товар вручную (FR-102, FR-103). Название и вариант уникальны без учёта регистра и лишних пробелов, как при импорте.
    /// Убранный из каталога товар с тем же названием и вариантом возвращается в каталог с новыми данными.
    /// </summary>
    public async Task<OperationResult<ProductResponse>> CreateAsync(ProductRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (name, variant) = Normalize(request);
        var key = CatalogParser.ProductKey(name, variant);
        var sameKey = (await db.Products.ToListAsync(ct))
            .Where(p => CatalogParser.ProductKey(p.Name, p.Variant) == key)
            .ToList();
        if (sameKey.Any(p => p.Active))
        {
            return Duplicate(name, variant);
        }

        var product = sameKey.FirstOrDefault();
        if (product is null)
        {
            product = new Product { Name = name };
            db.Products.Add(product);
        }

        var before = product.Active ? null : Snapshot(product);
        Apply(product, request, name, variant);
        product.Active = true;
        Audit(before is null ? "product.created" : "product.restored", product.Id, userId, before, Snapshot(product));
        await db.SaveChangesAsync(ct);
        return ToResponse(product);
    }

    public async Task<OperationResult<ProductResponse>> UpdateAsync(Guid id, ProductRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var products = await db.Products.Where(p => p.Active).ToListAsync(ct);
        var product = products.SingleOrDefault(p => p.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        var (name, variant) = Normalize(request);
        var key = CatalogParser.ProductKey(name, variant);
        if (products.Any(p => p.Id != id && CatalogParser.ProductKey(p.Name, p.Variant) == key))
        {
            return Duplicate(name, variant);
        }

        var before = Snapshot(product);
        Apply(product, request, name, variant);
        if (db.Entry(product).State == EntityState.Modified)
        {
            Audit("product.updated", product.Id, userId, before, Snapshot(product));
            await db.SaveChangesAsync(ct);
        }

        return ToResponse(product);
    }

    /// <summary>
    /// Убрать из каталога. Запись остаётся неактивной: на товар ссылаются продажи и карточки контент-плана,
    /// а агент и списки видят только активные товары.
    /// </summary>
    public async Task<OperationError?> DeleteAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id && p.Active, ct);
        if (product is null)
        {
            return NotFound();
        }

        product.Active = false;
        Audit("product.deleted", product.Id, userId, Snapshot(product), null);
        await db.SaveChangesAsync(ct);
        return null;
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

    private static (string Name, string? Variant) Normalize(ProductRequest request)
    {
        var variant = CatalogParser.Collapse(request.Variant ?? string.Empty);
        return (CatalogParser.Collapse(request.Name), variant.Length > 0 ? variant : null);
    }

    private static void Apply(Product product, ProductRequest request, string name, string? variant)
    {
        product.Name = name;
        product.Variant = variant;
        product.Price = request.Price;
        product.DirectCost = request.DirectCost;
        product.InStock = request.InStock;
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
    }

    private void Audit(string action, Guid productId, Guid userId, object? before, object? after) =>
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = action,
            ObjectType = "product",
            ObjectId = productId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, AuditJson),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, AuditJson),
        });

    private static object Snapshot(Product p) => new { p.Name, p.Variant, p.Price, p.DirectCost, p.InStock, p.Description, p.Active };

    private static OperationError Duplicate(string name, string? variant) =>
        OperationError.Invalid("name", variant is null
            ? $"«{name}» уже есть в каталоге. Измените его или укажите вариант"
            : $"«{name}, {variant}» уже есть в каталоге");

    private static OperationError NotFound() => OperationError.NotFound("Товар не найден");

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
