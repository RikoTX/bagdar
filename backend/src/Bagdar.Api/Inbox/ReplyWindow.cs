using Bagdar.Domain.Conversations;

namespace Bagdar.Api.Inbox;

/// <summary>
/// 24-часовое окно WhatsApp (FR-206): свободный текст можно отправить в течение 24 часов после последнего
/// сообщения клиента, позже — только одобренный шаблон. В Telegram окна нет: бот пишет тому, кто сам начал с ним чат.
/// </summary>
public static class ReplyWindow
{
    public static readonly TimeSpan Length = TimeSpan.FromHours(24);

    public static DateTimeOffset? ExpiresAt(DateTimeOffset? lastCustomerMessageAt) => lastCustomerMessageAt?.Add(Length);

    public static bool IsOpen(DateTimeOffset? lastCustomerMessageAt, DateTimeOffset now) =>
        ExpiresAt(lastCustomerMessageAt) is { } expires && now < expires;

    /// <summary>У канала есть окно ответа.</summary>
    public static bool AppliesTo(Channel channel) => channel == Channel.WhatsApp;

    /// <summary>Конец окна для экрана. Null — окна у канала нет или клиент ещё не писал.</summary>
    public static DateTimeOffset? ExpiresAt(Channel channel, DateTimeOffset? lastCustomerMessageAt) =>
        AppliesTo(channel) ? ExpiresAt(lastCustomerMessageAt) : null;

    /// <summary>Можно ли сейчас написать клиенту свободным текстом. Без сообщения клиента — нельзя ни в одном канале.</summary>
    public static bool CanSendText(Channel channel, DateTimeOffset? lastCustomerMessageAt, DateTimeOffset now) =>
        AppliesTo(channel) ? IsOpen(lastCustomerMessageAt, now) : lastCustomerMessageAt is not null;

    /// <summary>Кому отправлять в канале: wa_id для WhatsApp, chat_id для Telegram. Null — клиент не из этого канала.</summary>
    public static string? RecipientId(Channel channel, Customer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return channel switch
        {
            Channel.WhatsApp => customer.WhatsAppId,
            Channel.Telegram => customer.TelegramId,
            _ => null,
        };
    }
}
