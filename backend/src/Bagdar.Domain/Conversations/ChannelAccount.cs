using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>
/// Подключённый канал бизнеса (9.2): номер WhatsApp, бот Telegram. По <see cref="ExternalId"/> входящее событие находит бизнес.
/// WhatsApp работает через токен приложения Bagdar из секретов сервера. У Telegram свой токен бота у каждого бизнеса —
/// он хранится только зашифрованным (CH-11.10) и никогда не отдаётся на фронт.
/// </summary>
public sealed class ChannelAccount : BusinessEntity
{
    public Channel Channel { get; set; }

    /// <summary>Для WhatsApp — Phone number ID из Meta, для Telegram — id бота. Уникален среди всех бизнесов.</summary>
    public required string ExternalId { get; set; }

    /// <summary>Как канал видят клиенты: номер +7 700 123 45 67 или @имя_бота.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Подтверждённое Meta имя бизнеса в WhatsApp или название бота в Telegram.</summary>
    public string? VerifiedName { get; set; }

    /// <summary>Токен доступа канала, зашифрованный Data Protection. Для WhatsApp пусто.</summary>
    public string? EncryptedToken { get; set; }

    /// <summary>SHA-256 секрета в адресе вебхука Telegram (/webhooks/telegram/{secret}). Сам секрет не хранится.</summary>
    public string? WebhookSecretHash { get; set; }
}
