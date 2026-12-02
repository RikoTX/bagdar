using Bagdar.Domain.Common;

namespace Bagdar.Domain.Sales;

/// <summary>
/// Загруженный файл продаж (таблица datasets, 6.5): кто и когда загрузил, сколько строк принято и пропущено,
/// какие столбцы узнали. Строки продаж ссылаются на него и удаляются вместе с ним.
/// </summary>
public sealed class SalesDataset : BusinessEntity
{
    public required string FileName { get; set; }

    public Guid UploadedByUserId { get; set; }

    /// <summary>Сколько строк продаж принято.</summary>
    public int RowCount { get; set; }

    /// <summary>Сколько строк пропущено из-за ошибок, повторов или отмены.</summary>
    public int SkippedCount { get; set; }

    public DateOnly? PeriodStart { get; set; }

    public DateOnly? PeriodEnd { get; set; }

    /// <summary>Узнанные столбцы: поле → заголовок из файла, JSON.</summary>
    public required string ColumnsJson { get; set; }
}

/// <summary>Строка продажи из файла: одна позиция заказа. Суммы — в целых тенге.</summary>
public sealed class SaleRecord : BusinessEntity
{
    public Guid DatasetId { get; set; }

    /// <summary>Номер строки в файле, как в Excel.</summary>
    public int RowNumber { get; set; }

    public DateOnly SoldOn { get; set; }

    /// <summary>Ключ заказа: номер из файла, иначе дата и клиент, иначе сама строка. По нему считаются заказы и средний чек.</summary>
    public required string OrderKey { get; set; }

    public string? OrderNumber { get; set; }

    /// <summary>Клиент как в файле: телефон или имя.</summary>
    public string? Customer { get; set; }

    /// <summary>Нормализованный клиент для повторных покупок: 10 последних цифр телефона или имя строчными.</summary>
    public string? CustomerKey { get; set; }

    public required string ProductName { get; set; }

    public string? Variant { get; set; }

    /// <summary>Товар каталога, если нашёлся по названию и варианту.</summary>
    public Guid? ProductId { get; set; }

    public decimal Quantity { get; set; }

    /// <summary>Сумма позиции, ₸.</summary>
    public long Amount { get; set; }

    /// <summary>Себестоимость позиции, ₸: из файла или из каталога на момент загрузки. Null — неизвестна.</summary>
    public long? Cost { get; set; }

    public string? Channel { get; set; }
}
