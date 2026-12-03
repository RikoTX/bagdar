using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>На что согласие (9.3): сообщения клиенту и передача данных за рубеж (NFR-02).</summary>
public enum ConsentType
{
    Messaging,
    CrossBorderTransfer,
}

/// <summary>
/// Согласие клиента (9.3, consents): дано или отозвано, когда и откуда. Записи только добавляются —
/// действует последняя по каждому типу.
/// </summary>
public sealed class Consent : BusinessEntity
{
    public Guid CustomerId { get; set; }

    public ConsentType Type { get; set; }

    public bool Given { get; set; }

    public DateTimeOffset DecidedAt { get; set; }

    /// <summary>Откуда: канал, где клиент ответил.</summary>
    public Channel Source { get; set; }
}
