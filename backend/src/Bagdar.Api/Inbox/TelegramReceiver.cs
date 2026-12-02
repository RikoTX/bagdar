using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Inbox;

/// <summary>Регистрация вебхука Telegram: новый секрет в адресе и в заголовке, в базе — только его хеш.</summary>
public sealed class TelegramWebhooks(TelegramChannel telegram, IOptions<TelegramOptions> options)
{
    public const string PathPrefix = "/api/v1/webhooks/telegram/";

    /// <summary>Сообщения принимаются вебхуком (задан публичный адрес), иначе — опросом getUpdates.</summary>
    public bool Enabled => options.Value.UsesWebhook;

    /// <summary>Включить вебхук бота. Хеш секрета записывается в account, сохраняет вызывающий код.</summary>
    public async Task<string?> RegisterAsync(ChannelAccount account, string token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(account);
        var secret = ChannelSecrets.NewWebhookSecret();
        var url = new Uri(options.Value.WebhookBaseUrl!.TrimEnd('/') + PathPrefix + secret);
        var error = await telegram.SetWebhookAsync(token, url, secret, ct);
        if (error is null)
        {
            account.WebhookSecretHash = ChannelSecrets.Hash(secret);
        }

        return error;
    }
}

/// <summary>
/// Приём сообщений Telegram (CH-11.6, CH-11.8). Если задан публичный адрес сервера — при старте заново регистрирует
/// вебхуки всех ботов (адрес мог смениться). Иначе опрашивает getUpdates у каждого подключённого бота.
/// В обоих случаях update сохраняется сырым в webhook_events и разбирается в фоне <see cref="WebhookProcessor"/>,
/// повторы отсекаются по идентификатору сообщения.
/// </summary>
public sealed partial class TelegramReceiver(
    IServiceScopeFactory scopes,
    WebhookSignal signal,
    ChannelSecrets secrets,
    IOptions<TelegramOptions> options,
    ILogger<TelegramReceiver> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.UsesWebhook)
        {
            await RegisterWebhooksAsync(stoppingToken);
            return;
        }

        // Опрос: у каждого бота своя задача. Новые боты подхватываются, отключённые останавливаются.
        var running = new Dictionary<Guid, (CancellationTokenSource Stop, Task Task)>();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var accounts = await LoadAccountsAsync(stoppingToken);
                    foreach (var (id, poller) in running.Where(r => !accounts.ContainsKey(r.Key) || r.Value.Task.IsCompleted).ToList())
                    {
                        await poller.Stop.CancelAsync();
                        poller.Stop.Dispose();
                        running.Remove(id);
                    }

                    foreach (var account in accounts.Values.Where(a => !running.ContainsKey(a.Id)))
                    {
                        var stop = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        running[account.Id] = (stop, PollAsync(account, stop.Token));
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    LogRefreshFailed(logger, e);
                }

                await Task.Delay(RefreshInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Сервер останавливается
        }
        finally
        {
            foreach (var poller in running.Values)
            {
                await poller.Stop.CancelAsync();
            }

            await Task.WhenAll(running.Values.Select(r => r.Task));
            foreach (var poller in running.Values)
            {
                poller.Stop.Dispose();
            }
        }
    }

    private async Task<Dictionary<Guid, ChannelAccount>> LoadAccountsAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BagdarDbContext>().ChannelAccounts.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Channel == Channel.Telegram)
            .ToDictionaryAsync(a => a.Id, ct);
    }

    private async Task PollAsync(ChannelAccount account, CancellationToken ct)
    {
        try
        {
            var token = secrets.Unprotect(account.EncryptedToken);
            if (token is null)
            {
                LogTokenUnreadable(logger, account.ExternalId);
                await Task.Delay(MaxBackoff, ct);
                return;
            }

            // Бот мог раньше работать через вебхук — тогда getUpdates отвечает 409
            await using (var scope = scopes.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<TelegramChannel>().DeleteWebhookAsync(token, ct);
            }

            long? offset = null;
            var failures = 0;
            while (!ct.IsCancellationRequested)
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<TelegramChannel>().GetUpdatesAsync(token, offset, ct);
                if (result.Error is { } error)
                {
                    failures++;
                    if (failures == 1 || failures % 10 == 0)
                    {
                        LogPollFailed(logger, account.ExternalId, result.ErrorCode ?? 0, error);
                    }

                    var backoff = TimeSpan.FromSeconds(Math.Min(MaxBackoff.TotalSeconds, 5 * Math.Pow(2, Math.Min(failures - 1, 6))));
                    await Task.Delay(backoff, ct);
                    continue;
                }

                failures = 0;
                if (result.Updates.Count == 0)
                {
                    continue;
                }

                var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();
                foreach (var update in result.Updates)
                {
                    db.WebhookEvents.Add(new WebhookEvent
                    {
                        Channel = Channel.Telegram,
                        Payload = TelegramUpdate.Wrap(account.Id, update),
                        Status = WebhookEventStatus.Pending,
                    });
                }

                await db.SaveChangesAsync(ct);
                signal.Notify();

                // Следующий запрос с offset подтверждает Telegram, что эти update получены. До сохранения в базу — не подтверждаем.
                offset = result.Updates.Max(u => u.GetProperty("update_id").GetInt64()) + 1;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Бота отключили или сервер останавливается
        }
        catch (Exception e)
        {
            // Задача завершится, и цикл выше запустит её заново
            LogPollCrashed(logger, account.ExternalId, e);
        }
    }

    private async Task RegisterWebhooksAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();
            var webhooks = scope.ServiceProvider.GetRequiredService<TelegramWebhooks>();
            var accounts = await db.ChannelAccounts.IgnoreQueryFilters().Where(a => a.Channel == Channel.Telegram).ToListAsync(ct);
            foreach (var account in accounts)
            {
                var token = secrets.Unprotect(account.EncryptedToken);
                var error = token is null ? "токен не расшифровался" : await webhooks.RegisterAsync(account, token, ct);
                if (error is not null)
                {
                    LogWebhookFailed(logger, account.ExternalId, error);
                }
            }

            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogRefreshFailed(logger, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Telegram receiver could not load bots")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Telegram bot {BotId}: token cannot be decrypted, reconnect the bot")]
    private static partial void LogTokenUnreadable(ILogger logger, string botId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {BotId}: getUpdates failed {Code} {Error}")]
    private static partial void LogPollFailed(ILogger logger, string botId, int code, string error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Telegram bot {BotId}: polling stopped and will restart")]
    private static partial void LogPollCrashed(ILogger logger, string botId, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {BotId}: setWebhook failed: {Error}")]
    private static partial void LogWebhookFailed(ILogger logger, string botId, string error);
}
