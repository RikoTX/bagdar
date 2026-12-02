using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>Состояние обработки сырого события вебхука.</summary>
public enum WebhookEventStatus
{
    Pending,
    Processed,
    Failed,
}

/// <summary>
/// Сырое событие вебхука канала (раздел 11): сохраняется до обработки, сервер сразу отвечает 200,
/// обработка идёт в фоне. Не привязано к бизнесу: бизнес определяется при обработке.
/// </summary>
public sealed class WebhookEvent : Entity
{
    public Channel Channel { get; set; }

    public required string Payload { get; set; }

    public WebhookEventStatus Status { get; set; }

    public int Attempts { get; set; }

    public string? Error { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }
}
