namespace Bagdar.Infrastructure.Channels.Telegram;

/// <summary>
/// Настройки Telegram Bot API (appsettings: Telegram). Токены ботов — у каждого бизнеса свои, в базе в зашифрованном виде.
/// Сообщения принимаются одним из двух способов:
/// вебхук, если задан публичный HTTPS-адрес сервера Telegram__WebhookBaseUrl (боевой сервер),
/// иначе опрос getUpdates — работает без публичного адреса, например на компьютере разработчика.
/// </summary>
public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    /// <summary>Адрес Bot API.</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Публичный HTTPS-адрес API, например https://api.bagdar.kz. Пусто — опрос getUpdates.</summary>
    public string? WebhookBaseUrl { get; set; }

    /// <summary>Сколько секунд Telegram держит запрос getUpdates, если новых сообщений нет.</summary>
    public int PollTimeoutSeconds { get; set; }

    public bool UsesWebhook => !string.IsNullOrWhiteSpace(WebhookBaseUrl);
}
