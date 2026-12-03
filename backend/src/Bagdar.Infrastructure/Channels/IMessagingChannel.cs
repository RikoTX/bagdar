using Bagdar.Domain.Conversations;

namespace Bagdar.Infrastructure.Channels;

/// <summary>Итог отправки: идентификатор сообщения в канале или понятная причина ошибки.</summary>
public sealed record ChannelSendResult(bool Succeeded, string? ExternalId, string? Error)
{
    public static ChannelSendResult Ok(string externalId) => new(true, externalId, null);

    public static ChannelSendResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// Отправка сообщений через канал (раздел 11, принцип 7): ядро не знает, WhatsApp это или Telegram.
/// Приём сообщений у каждого канала свой — через его вебхук.
/// </summary>
public interface IMessagingChannel
{
    Channel Channel { get; }

    /// <summary>Канал настроен на сервере (есть ключи доступа).</summary>
    bool IsConfigured { get; }

    /// <summary>Свободный текст клиенту. Окно ответа проверяет вызывающий код до отправки.</summary>
    Task<ChannelSendResult> SendTextAsync(ChannelAccount account, string recipientId, string text, CancellationToken ct);

    /// <summary>Текст с кнопками ответа. Канал без кнопок отправляет только текст — клиент отвечает словами.</summary>
    Task<ChannelSendResult> SendChoicesAsync(ChannelAccount account, string recipientId, string text, IReadOnlyList<string> choices, CancellationToken ct) =>
        SendTextAsync(account, recipientId, text, ct);
}
