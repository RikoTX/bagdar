using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Products;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Businesses;
using Bagdar.Domain.Sales;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Sales;

/// <summary>Загрузка продаж из файла (FR-501, FR-503), список загрузок и сводка для главной (FR-505).</summary>
public sealed class SalesService(BagdarDbContext db, TimeProvider timeProvider)
{
    /// <summary>Максимальный размер файла продаж (FR-501).</summary>
    public const long MaxFileBytes = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<SalesDatasetResponse>> ListAsync(CancellationToken ct)
    {
        var datasets = await db.SalesDatasets.AsNoTracking().OrderByDescending(d => d.CreatedAt).ToListAsync(ct);
        return datasets.Select(ToResponse).ToList();
    }

    /// <summary>
    /// Загрузка: строки с ошибками, отменённые заказы и уже загруженные ранее строки пропускаются с причиной.
    /// Товары сопоставляются с каталогом по названию и варианту, себестоимость берётся из файла или каталога.
    /// </summary>
    public async Task<OperationResult<SalesUploadResponse>> UploadAsync(Stream content, string fileName, Guid userId, CancellationToken ct)
    {
        SalesParseResult parsed;
        try
        {
            var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
            parsed = SalesParser.Parse(CatalogFileReader.Read(content, fileName), today);
        }
        catch (CatalogFileException e)
        {
            return ProductsService.InvalidFile(e.Message);
        }

        var errors = parsed.Errors.ToList();
        var sales = new List<ParsedSale>();
        foreach (var sale in parsed.Rows)
        {
            if (string.Equals(sale.ProductName, SalesTemplate.PlaceholderProduct, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new CatalogRowError(sale.RowNumber, "Это строка-пример из шаблона — замените её своими продажами"));
            }
            else
            {
                sales.Add(sale);
            }
        }

        // Строки, которые уже есть в прошлых загрузках, не удваивают продажи
        var alreadyLoaded = 0;
        if (sales.Count > 0)
        {
            var from = sales.Min(s => s.SoldOn);
            var to = sales.Max(s => s.SoldOn);
            var existing = await db.SaleRecords.AsNoTracking()
                .Where(s => s.SoldOn >= from && s.SoldOn <= to)
                .Select(s => new { s.SoldOn, s.OrderNumber, s.Customer, s.ProductName, s.Variant, s.Quantity, s.Amount })
                .ToListAsync(ct);
            var known = existing
                .Select(s => SalesParser.SaleKey(s.SoldOn, s.OrderNumber, s.Customer, s.ProductName, s.Variant, s.Quantity, s.Amount))
                .ToHashSet(StringComparer.Ordinal);

            var fresh = sales.Where(s => !known.Contains(SalesParser.SaleKey(s))).ToList();
            alreadyLoaded = sales.Count - fresh.Count;
            sales = fresh;
        }

        var catalog = await db.Products.AsNoTracking().Where(p => p.Active).ToListAsync(ct);
        var byKey = new Dictionary<string, Product>(StringComparer.Ordinal);
        foreach (var product in catalog)
        {
            byKey.TryAdd(CatalogParser.ProductKey(product.Name, product.Variant), product);
        }

        // Без варианта в файле — по одному названию, если такой товар в каталоге один
        var byName = catalog
            .GroupBy(p => CatalogParser.ProductKey(p.Name, null).Split('\u001f')[0], StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);

        var dataset = new SalesDataset
        {
            FileName = Path.GetFileName(fileName),
            UploadedByUserId = userId,
            RowCount = sales.Count,
            SkippedCount = errors.Count + parsed.CancelledRows.Count + alreadyLoaded,
            PeriodStart = sales.Count > 0 ? sales.Min(s => s.SoldOn) : null,
            PeriodEnd = sales.Count > 0 ? sales.Max(s => s.SoldOn) : null,
            ColumnsJson = JsonSerializer.Serialize(parsed.Columns.ToDictionary(c => FieldName(c.Key), c => c.Value), Json),
        };

        var matched = 0;
        var withoutCost = 0;
        var records = new List<SaleRecord>(sales.Count);
        foreach (var sale in sales)
        {
            var product = FindProduct(sale, byKey, byName);
            if (product is not null)
            {
                matched++;
            }

            // Себестоимость 0 в каталоге означает «не указана»
            var cost = sale.Cost
                ?? (product is { DirectCost: > 0 } ? (long)Math.Round(product.DirectCost * sale.Quantity, MidpointRounding.AwayFromZero) : null);
            if (cost is null)
            {
                withoutCost++;
            }

            var customerKey = SalesParser.CustomerKey(sale.Customer);
            records.Add(new SaleRecord
            {
                DatasetId = dataset.Id,
                RowNumber = sale.RowNumber,
                SoldOn = sale.SoldOn,
                OrderKey = OrderKey(sale, customerKey, dataset.Id),
                OrderNumber = sale.OrderNumber,
                Customer = sale.Customer,
                CustomerKey = customerKey,
                ProductName = sale.ProductName,
                Variant = sale.Variant,
                ProductId = product?.Id,
                Quantity = sale.Quantity,
                Amount = sale.Amount,
                Cost = cost,
                Channel = sale.Channel,
            });
        }

        var columns = parsed.Columns.Select(c => new ImportColumnResponse(FieldName(c.Key), c.Value)).ToList();
        var rowErrors = errors.OrderBy(e => e.RowNumber).Select(e => new ImportRowErrorResponse(e.RowNumber, e.Message)).ToList();
        if (records.Count == 0)
        {
            // Новых продаж нет — пустую загрузку не сохраняем
            return new SalesUploadResponse(
                null, dataset.FileName, 0, null, null, columns, parsed.IgnoredColumns, rowErrors, parsed.CancelledRows.Count, alreadyLoaded, 0, 0);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.SalesDatasets.Add(dataset);
        db.SaleRecords.AddRange(records);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "dataset.uploaded",
            ObjectType = "dataset",
            ObjectId = dataset.Id,
            AfterJson = JsonSerializer.Serialize(new { dataset.FileName, rows = records.Count, skipped = errors.Count, cancelled = parsed.CancelledRows.Count, alreadyLoaded, matched, withoutCost }, Json),
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new SalesUploadResponse(
            ToResponse(dataset),
            dataset.FileName,
            records.Count,
            dataset.PeriodStart,
            dataset.PeriodEnd,
            columns,
            parsed.IgnoredColumns,
            rowErrors,
            parsed.CancelledRows.Count,
            alreadyLoaded,
            matched,
            withoutCost);
    }

    /// <summary>Удаляет загрузку вместе с её продажами — сводка пересчитывается без них.</summary>
    public async Task<OperationResult<bool>> DeleteAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var dataset = await db.SalesDatasets.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (dataset is null)
        {
            return OperationError.NotFound("Загрузка не найдена");
        }

        db.SalesDatasets.Remove(dataset);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "dataset.deleted",
            ObjectType = "dataset",
            ObjectId = dataset.Id,
            BeforeJson = JsonSerializer.Serialize(new { dataset.FileName, rows = dataset.RowCount }, Json),
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<OperationResult<SalesSummaryResponse>> SummaryAsync(int days, CancellationToken ct)
    {
        if (!SalesSummaryCalculator.AllowedDays.Contains(days))
        {
            return OperationError.Invalid("days", $"Период: {string.Join(", ", SalesSummaryCalculator.AllowedDays)} дней");
        }

        var facts = await db.SaleRecords.AsNoTracking()
            .Select(s => new SaleFact(s.SoldOn, s.OrderKey, s.CustomerKey, s.ProductName, s.Variant, s.Quantity, s.Amount, s.Cost, s.Channel))
            .ToListAsync(ct);
        return SalesSummaryCalculator.Build(facts, days);
    }

    private static Product? FindProduct(ParsedSale sale, Dictionary<string, Product> byKey, Dictionary<string, Product> byName)
    {
        if (byKey.TryGetValue(CatalogParser.ProductKey(sale.ProductName, sale.Variant), out var exact))
        {
            return exact;
        }

        return sale.Variant is null && byName.TryGetValue(CatalogParser.ProductKey(sale.ProductName, null).Split('\u001f')[0], out var single)
            ? single
            : null;
    }

    /// <summary>Номер заказа из файла; без него — покупки клиента за день; без клиента — каждая строка отдельно.</summary>
    private static string OrderKey(ParsedSale sale, string? customerKey, Guid datasetId) =>
        sale.OrderNumber is { } number
            ? $"n:{number.ToLowerInvariant()}"
            : customerKey is not null
                ? $"c:{sale.SoldOn:yyyy-MM-dd}:{customerKey}"
                : $"r:{datasetId:N}:{sale.RowNumber}";

    private static SalesDatasetResponse ToResponse(SalesDataset d) =>
        new(d.Id, d.FileName, d.RowCount, d.SkippedCount, d.PeriodStart, d.PeriodEnd, d.CreatedAt);

    private static string FieldName(SalesField field) => field switch
    {
        SalesField.Date => "date",
        SalesField.OrderNumber => "orderNumber",
        SalesField.Customer => "customer",
        SalesField.Product => "product",
        SalesField.Variant => "variant",
        SalesField.Quantity => "quantity",
        SalesField.Amount => "amount",
        SalesField.UnitPrice => "unitPrice",
        SalesField.Cost => "cost",
        SalesField.Channel => "channel",
        SalesField.Status => "status",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };
}
