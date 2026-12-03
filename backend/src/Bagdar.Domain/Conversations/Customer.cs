using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>Покупатель бизнеса, который пишет в мессенджер (9.2).</summary>
public sealed class Customer : BusinessEntity
{
    /// <summary>Имя из профиля мессенджера. Может быть пустым.</summary>
    public string? Name { get; set; }

    /// <summary>Телефон в формате +77001234567.</summary>
    public string? Phone { get; set; }

    /// <summary>Идентификатор в WhatsApp (wa_id) — номер без плюса.</summary>
    public string? WhatsAppId { get; set; }

    /// <summary>Идентификатор пользователя Telegram. В личном чате с ботом он же — chat_id для ответа.</summary>
    public string? TelegramId { get; set; }

    /// <summary>Имя пользователя Telegram без @. Может быть пустым.</summary>
    public string? TelegramUsername { get; set; }

    /// <summary>Язык общения: ru или kk. Определяется по сообщениям.</summary>
    public string? Language { get; set; }

    /// <summary>Когда клиенту отправили запрос согласия. Null — ещё не спрашивали.</summary>
    public DateTimeOffset? ConsentRequestedAt { get; set; }
}
