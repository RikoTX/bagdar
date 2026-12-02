namespace Bagdar.Domain.Conversations;

/// <summary>Канал переписки (раздел 11). Подключаются WhatsApp и Telegram, Instagram — позже.</summary>
public enum Channel
{
    WhatsApp,
    Instagram,
    Telegram,
}

/// <summary>Кто написал сообщение (9.2).</summary>
public enum MessageAuthor
{
    Customer,
    Ai,
    Human,
}

/// <summary>Статус доставки сообщения. Входящие — Received, исходящие идут Sent → Delivered → Read или Failed.</summary>
public enum DeliveryStatus
{
    Received,
    Sent,
    Delivered,
    Read,
    Failed,
}
