namespace Bagdar.Infrastructure.Channels.WhatsApp;

/// <summary>
/// Настройки WhatsApp Cloud API (appsettings: WhatsApp). Секреты — только в .env или переменных окружения сервера:
/// WhatsApp__AccessToken, WhatsApp__AppSecret, WhatsApp__VerifyToken. Без них канал выключен, остальное API работает.
/// </summary>
public sealed class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    /// <summary>Адрес Graph API Meta.</summary>
    public string GraphBaseUrl { get; set; } = string.Empty;

    /// <summary>Версия Graph API, например v23.0.</summary>
    public string GraphApiVersion { get; set; } = string.Empty;

    /// <summary>Постоянный токен системного пользователя с правами whatsapp_business_messaging и whatsapp_business_management.</summary>
    public string? AccessToken { get; set; }

    /// <summary>Секрет приложения Meta: им проверяется подпись X-Hub-Signature-256 у вебхуков.</summary>
    public string? AppSecret { get; set; }

    /// <summary>Строка, которую Meta присылает при подключении вебхука. Придумывается самим и вписывается в Meta.</summary>
    public string? VerifyToken { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(AppSecret) && !string.IsNullOrWhiteSpace(VerifyToken);

    /// <summary>Заданы либо все три секрета, либо ни одного: половина настройки — ошибка, о ней нужно узнать при старте.</summary>
    public bool IsConsistent =>
        IsConfigured || (string.IsNullOrWhiteSpace(AccessToken) && string.IsNullOrWhiteSpace(AppSecret) && string.IsNullOrWhiteSpace(VerifyToken));
}
