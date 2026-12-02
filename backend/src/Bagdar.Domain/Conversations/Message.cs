using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>Сообщение в диалоге (9.2). Время сообщения — <see cref="SentAt"/>.</summary>
public sealed class Message : BusinessEntity
{
    public Guid ConversationId { get; set; }

    public MessageAuthor Author { get; set; }

    /// <summary>Человек, который написал ответ. Для клиента и агента — null.</summary>
    public Guid? UserId { get; set; }

    public required string Text { get; set; }

    /// <summary>Идентификатор сообщения в канале (wamid). Уникален в канале — защита от повторных вебхуков.</summary>
    public string? ExternalId { get; set; }

    public DeliveryStatus DeliveryStatus { get; set; }

    /// <summary>Причина ошибки доставки от канала.</summary>
    public string? DeliveryError { get; set; }

    /// <summary>Когда сообщение отправлено: для входящих — время из канала.</summary>
    public DateTimeOffset SentAt { get; set; }
}
