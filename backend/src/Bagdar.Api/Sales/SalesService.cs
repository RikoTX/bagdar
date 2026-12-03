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
    /// Предпросмотр (FR-502): заголовки, предложенное или присланное сопоставление и что получится при загрузке.
    /// Без обязательных полей в сопоставлении строки не разбираются — человек сначала выбирает столбцы.
    /// </summary>
    public async Task<OperationResult<SalesPreviewResponse>> PreviewAsync(Stream content, string fileName, SalesParseOptions? options, CancellationToken ct)
    {
        IReadOnlyList<string[]> table;
        IReadOnlyList<string> headers;
        try
        {
            table = CatalogFileReader.Read(content, fileName);
            headers = SalesParser.Headers(table);
        }
        catch (CatalogFileException e)
        {
            return ProductsService.InvalidFile(e.Message);
        }

        var mapping = options?.Mapping ?? SalesParser.ProposeMapping(headers);
        var mappingResponse = mapping.Select(m => new ImportColumnResponse(FieldName(m.Key), m.Value)).ToList();
        var missing = SalesParser.MissingRequired(mapping.Keys.ToList());
        if (missing.Count > 0)
        {
            return new SalesPreviewResponse(Path.GetFileName(fileName), headers, mappingResponse, missing, 0, 0, 0, 0, []);
        }

        var parsed = await ParseAsync(table, options is null ? new SalesParseOptions(mapping, null, null) : options with { Mapping = mapping }, ct);
        if (parsed.Error is { } error)
        {
            return error;
        }

        var p = parsed.Value!;
        return new SalesPreviewResponse(
            Path.GetFileName(fileName),
            headers,
            mappingResponse,
            [],
            p.Sales.Count,
            p.Result.CancelledRows.Count,
            p.AlreadyLoaded,
            p.Result.ExcludedRows.Count,
            p.Errors.OrderBy(e => e.RowNumber)
                .Select(e => new SalesPreviewErrorResponse(
                    e.RowNumber,
                    e.Message,
                    p.Result.ErrorRowValues.TryGetValue(e.RowNumber, out var values)
                        ? values.ToDictionary(v => FieldName(v.Key), v => v.Value)
                        : new Dictionary<string, string>()))
                .ToList());
    }

    /// <summary>
    /// Загрузка после подтверждения сопоставления человеком (FR-502): без подтверждённых столбцов продажи не сохраняются,
    /// значит и расчёт не запускается. Исправленные и исключённые строки применяются при разборе (FR-504).
    /// Строки с ошибками, отменённые заказы и уже загруженные ранее строки пропускаются с причиной.
    /// Товары сопоставляются с каталогом по названию и варианту, себестоимость берётся из файла или каталога.
    /// </summary>
    public async Task<OperationResult<SalesUploadResponse>> UploadAsync(Stream content, string fileName, SalesParseOptions options, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Mapping is not { } mapping || SalesParser.MissingRequired(mapping.Keys.ToList()).Count > 0)
        {
            return OperationError.Invalid("mapping", "Подтвердите, какой столбец файла чем считать: нужны дата, товар и сумма или цена");
        }

        IReadOnlyList<string[]> table;
        try
        {
            table = CatalogFileReader.Read(content, fileName);
        }
        catch (CatalogFileException e)
        {
            return ProductsService.InvalidFile(e.Message);
        }

        var parsedResult = await ParseAsync(table, options, ct);
        if (parsedResult.Error is { } parseError)
        {
            return parseError;
        }

        var parsed = parsedResult.Value!.Result;
        var errors = parsedResult.Value.Errors;
        var sales = parsedResult.Value.Sales;
        var alreadyLoaded = parsedResult.Value.AlreadyLoaded;

        var catalog = await db.Products.AsNoTracking().Where(p => p.Active).ToListAsync(ct);
        var finder = new ProductFinder(catalog);

        var dataset = new SalesDataset
        {
            FileName = Path.GetFileName(fileName),
            UploadedByUserId = userId,
            RowCount = sales.Count,
            SkippedCount = errors.Count + parsed.CancelledRows.Count + alreadyLoaded + parsed.ExcludedRows.Count,
            PeriodStart = sales.Count > 0 ? sales.Min(s => s.SoldOn) : null,
            PeriodEnd = sales.Count > 0 ? sales.Max(s => s.SoldOn) : null,
            ColumnsJson = JsonSerializer.Serialize(parsed.Columns.ToDictionary(c => FieldName(c.Key), c => c.Value), Json),
        };

        var matched = 0;
        var withoutCost = 0;
        var records = new List<SaleRecord>(sales.Count);
        foreach (var sale in sales)
        {
            var product = finder.Find(sale.ProductName, sale.Variant);
            if (product is not null)
            {
                matched++;
            }

            var cost = CostFor(sale.Cost, product, sale.Quantity);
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
                OrderKey = OrderKey(sale.OrderNumber, sale.SoldOn, customerKey, dataset.Id, sale.RowNumber),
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
            AfterJson = JsonSerializer.Serialize(
                new
                {
                    dataset.FileName,
                    rows = records.Count,
                    skipped = errors.Count,
                    cancelled = parsed.CancelledRows.Count,
                    alreadyLoaded,
                    matched,
                    withoutCost,
                    mappingConfirmed = columns,
                    fixedRows = options.Fixes?.Keys.Order().ToList() ?? [],
                    excludedRows = parsed.ExcludedRows,
                },
                Json),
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

    /// <summary>Строки загрузки по порядку файла, страницами (FR-504).</summary>
    public async Task<OperationResult<SaleRowsResponse>> RowsAsync(Guid id, int offset, int limit, CancellationToken ct)
    {
        if (!await db.SalesDatasets.AnyAsync(d => d.Id == id, ct))
        {
            return OperationError.NotFound("Загрузка не найдена");
        }

        if (offset < 0 || limit is < 1 or > 200)
        {
            return OperationError.Invalid("limit", "Страница: offset от 0, limit от 1 до 200");
        }

        var query = db.SaleRecords.AsNoTracking().Where(s => s.DatasetId == id);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(s => s.RowNumber).Skip(offset).Take(limit)
            .Select(s => new SaleRowResponse(s.Id, s.RowNumber, s.SoldOn, s.OrderNumber, s.Customer, s.ProductName, s.Variant, s.Quantity, s.Amount, s.Cost, s.Channel))
            .ToListAsync(ct);
        return new SaleRowsResponse(total, rows);
    }

    /// <summary>
    /// Исправление и исключение строк загрузки (FR-504). Данные анализа продаж меняются, поэтому input_hash
    /// подтверждённой версии перестаёт совпадать: подтверждение снимается, «Пересчитать» даёт новую версию (HR-5.1.2).
    /// Исключённая строка удаляется, её прежние значения остаются в журнале.
    /// </summary>
    public async Task<OperationResult<SalesDatasetResponse>> UpdateRowsAsync(Guid id, SaleRowsPatchRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var dataset = await db.SalesDatasets.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (dataset is null)
        {
            return OperationError.NotFound("Загрузка не найдена");
        }

        var updates = request.Updates ?? [];
        var excluded = (request.Excluded ?? []).ToHashSet();
        var ids = updates.Select(u => u.Id).Concat(excluded).ToHashSet();
        if (updates.Any(u => excluded.Contains(u.Id)))
        {
            return OperationError.Invalid("excluded", "Строку нельзя одновременно исправить и исключить");
        }

        var maxDate = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(1);
        if (updates.FirstOrDefault(u => u.SoldOn > maxDate) is { } future)
        {
            return OperationError.Invalid("updates", $"Дата {future.SoldOn:dd.MM.yyyy} вне допустимого периода");
        }

        var records = await db.SaleRecords.Where(s => s.DatasetId == id && ids.Contains(s.Id)).ToListAsync(ct);
        if (records.Count != ids.Count)
        {
            return OperationError.NotFound("Строка не найдена — возможно, её уже исключили. Обновите страницу");
        }

        var catalog = await db.Products.AsNoTracking().Where(p => p.Active).ToListAsync(ct);
        var finder = new ProductFinder(catalog);
        var before = records.Select(Snapshot).ToList();
        var byId = records.ToDictionary(r => r.Id);

        foreach (var update in updates)
        {
            var record = byId[update.Id];
            var product = finder.Find(update.ProductName.Trim(), Clean(update.Variant));
            var customerKey = SalesParser.CustomerKey(update.Customer);
            record.SoldOn = update.SoldOn;
            record.OrderNumber = Clean(update.OrderNumber);
            record.Customer = Clean(update.Customer);
            record.CustomerKey = customerKey;
            record.ProductName = update.ProductName.Trim();
            record.Variant = Clean(update.Variant);
            record.ProductId = product?.Id;
            record.Quantity = update.Quantity;
            record.Amount = update.Amount;
            record.Cost = CostFor(update.Cost, product, update.Quantity);
            record.Channel = Clean(update.Channel);
            record.OrderKey = OrderKey(record.OrderNumber, record.SoldOn, customerKey, dataset.Id, record.RowNumber);
        }

        db.SaleRecords.RemoveRange(records.Where(r => excluded.Contains(r.Id)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);

        var remaining = db.SaleRecords.Where(s => s.DatasetId == id);
        dataset.RowCount = await remaining.CountAsync(ct);
        dataset.SkippedCount += excluded.Count;
        dataset.PeriodStart = dataset.RowCount > 0 ? await remaining.MinAsync(s => s.SoldOn, ct) : null;
        dataset.PeriodEnd = dataset.RowCount > 0 ? await remaining.MaxAsync(s => s.SoldOn, ct) : null;
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "dataset.rows_changed",
            ObjectType = "dataset",
            ObjectId = dataset.Id,
            BeforeJson = JsonSerializer.Serialize(before, Json),
            AfterJson = JsonSerializer.Serialize(
                new { updated = records.Where(r => !excluded.Contains(r.Id)).Select(Snapshot), excluded = excluded.Count },
                Json),
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToResponse(dataset);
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

    /// <summary>
    /// Разбор с решениями человека, проверка строк-примеров из шаблона и строк, которые уже есть в прошлых загрузках.
    /// </summary>
    private async Task<OperationResult<ParsedUpload>> ParseAsync(IReadOnlyList<string[]> table, SalesParseOptions options, CancellationToken ct)
    {
        SalesParseResult parsed;
        try
        {
            var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
            parsed = SalesParser.Parse(table, today, options);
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

        return new ParsedUpload(parsed, errors, sales, alreadyLoaded);
    }

    private sealed record ParsedUpload(SalesParseResult Result, List<CatalogRowError> Errors, List<ParsedSale> Sales, int AlreadyLoaded);

    /// <summary>Товар каталога по названию и варианту; без варианта — по одному названию, если такой товар в каталоге один.</summary>
    private sealed class ProductFinder
    {
        private readonly Dictionary<string, Product> byKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Product> byName;

        public ProductFinder(List<Product> catalog)
        {
            foreach (var product in catalog)
            {
                byKey.TryAdd(CatalogParser.ProductKey(product.Name, product.Variant), product);
            }

            byName = catalog
                .GroupBy(p => NameKey(p.Name), StringComparer.Ordinal)
                .Where(g => g.Count() == 1)
                .ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
        }

        public Product? Find(string name, string? variant)
        {
            if (byKey.TryGetValue(CatalogParser.ProductKey(name, variant), out var exact))
            {
                return exact;
            }

            return variant is null && byName.TryGetValue(NameKey(name), out var single) ? single : null;
        }

        private static string NameKey(string name) => CatalogParser.ProductKey(name, null).Split('\u001f')[0];
    }

    /// <summary>Себестоимость позиции: из файла или правки, иначе из каталога. Себестоимость 0 в каталоге означает «не указана».</summary>
    private static long? CostFor(long? given, Product? product, decimal quantity) =>
        given ?? (product is { DirectCost: > 0 } ? (long)Math.Round(product.DirectCost * quantity, MidpointRounding.AwayFromZero) : null);

    /// <summary>Номер заказа из файла; без него — покупки клиента за день; без клиента — каждая строка отдельно.</summary>
    private static string OrderKey(string? orderNumber, DateOnly soldOn, string? customerKey, Guid datasetId, int rowNumber) =>
        orderNumber is { } number
            ? $"n:{number.ToLowerInvariant()}"
            : customerKey is not null
                ? $"c:{soldOn:yyyy-MM-dd}:{customerKey}"
                : $"r:{datasetId:N}:{rowNumber}";

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static object Snapshot(SaleRecord r) =>
        new { r.Id, r.RowNumber, r.SoldOn, r.OrderNumber, r.Customer, r.ProductName, r.Variant, r.Quantity, r.Amount, r.Cost, r.Channel };

    private static SalesDatasetResponse ToResponse(SalesDataset d) =>
        new(d.Id, d.FileName, d.RowCount, d.SkippedCount, d.PeriodStart, d.PeriodEnd, d.CreatedAt);

    /// <summary>Поле по имени из API: date, product, amount …; null — такого поля нет.</summary>
    public static SalesField? ParseField(string name) =>
        Enum.GetValues<SalesField>().Cast<SalesField?>().FirstOrDefault(f => FieldName(f!.Value) == name);

    public static string FieldName(SalesField field) => field switch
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
