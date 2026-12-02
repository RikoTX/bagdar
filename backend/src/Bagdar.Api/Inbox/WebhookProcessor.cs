using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Threading = System.Threading.Channels;

namespace Bagdar.Api.Inbox;

/// <summary>Сигнал фоновой обработке: пришло новое событие вебхука, разобрать сейчас, не дожидаясь опроса.</summary>
public sealed class WebhookSignal
{
    private readonly Threading.Channel<bool> _channel = Threading.Channel.CreateBounded<bool>(
        new Threading.BoundedChannelOptions(1) { FullMode = Threading.BoundedChannelFullMode.DropWrite });

    public void Notify() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(timeout);
        try
        {
            await _channel.Reader.ReadAsync(timer.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Таймаут опроса — проверить базу всё равно
        }
    }
}

/// <summary>
/// Фоновая обработка сырых событий вебхуков (раздел 11): по сигналу и раз в несколько секунд берёт
/// необработанные события из webhook_events. После сбоя событие повторяется, после пяти попыток — Failed.
/// Переживает перезапуск сервера: необработанное остаётся в базе.
/// </summary>
public sealed partial class WebhookProcessor(
    IServiceScopeFactory scopes,
    WebhookSignal signal,
    ILogger<WebhookProcessor> logger) : BackgroundService
{
    private const int MaxAttempts = 5;
    private const int BatchSize = 20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await ProcessBatchAsync(stoppingToken) == BatchSize)
                {
                    // Пачка была полной — сразу следующая
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogBatchFailed(logger, e);
            }

            await signal.WaitAsync(PollInterval, stoppingToken);
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();
        var whatsApp = scope.ServiceProvider.GetRequiredService<InboundWhatsAppHandler>();
        var telegram = scope.ServiceProvider.GetRequiredService<InboundTelegramHandler>();

        var events = await db.WebhookEvents
            .Where(e => e.Status == WebhookEventStatus.Pending)
            .OrderBy(e => e.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        foreach (var webhookEvent in events)
        {
            webhookEvent.Attempts++;
            try
            {
                await (webhookEvent.Channel switch
                {
                    Channel.WhatsApp => whatsApp.HandleAsync(webhookEvent.Payload, ct),
                    Channel.Telegram => telegram.HandleAsync(webhookEvent.Payload, ct),
                    _ => throw new NotSupportedException($"События канала {webhookEvent.Channel} не обрабатываются"),
                });
                webhookEvent.Status = WebhookEventStatus.Processed;
                webhookEvent.ProcessedAt = DateTimeOffset.UtcNow;
                webhookEvent.Error = null;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogEventFailed(logger, webhookEvent.Id, webhookEvent.Attempts, e);
                webhookEvent.Error = e.Message.Length > 2000 ? e.Message[..2000] : e.Message;
                if (webhookEvent.Attempts >= MaxAttempts)
                {
                    webhookEvent.Status = WebhookEventStatus.Failed;
                }
            }

            await db.SaveChangesAsync(ct);
        }

        return events.Count;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook batch failed")]
    private static partial void LogBatchFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook event {EventId} failed, attempt {Attempt}")]
    private static partial void LogEventFailed(ILogger logger, Guid eventId, int attempt, Exception exception);
}
