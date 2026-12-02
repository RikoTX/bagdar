using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Channels.WhatsApp;
using Bagdar.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bagdar.Infrastructure;

public static class DependencyInjection
{
    /// <summary>База данных и сервисы инфраструктуры. Строка подключения обязательна.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<BagdarDbContext>(options => options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention());

        // Ключи шифрования cookie и токенов каналов — в базе, чтобы переживали перезапуск и пересборку контейнера (CH-11.10)
        services.AddDataProtection()
            .SetApplicationName("Bagdar")
            .PersistKeysToDbContext<BagdarDbContext>();
        services.AddSingleton<ChannelSecrets>();

        // Каналы переписки (раздел 11). Настройки WhatsApp и Telegram привязываются в Program.cs из одноимённых секций.
        services.AddHttpClient<WhatsAppChannel>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddTransient<IMessagingChannel>(sp => sp.GetRequiredService<WhatsAppChannel>());

        // Токен бота — часть адреса запроса: стандартные логи HttpClient записали бы его, поэтому они выключены.
        // Таймаут задаётся на каждый вызов: getUpdates держит соединение дольше обычного запроса.
        services.AddHttpClient<TelegramChannel>(client => client.Timeout = Timeout.InfiniteTimeSpan).RemoveAllLoggers();
        services.AddTransient<IMessagingChannel>(sp => sp.GetRequiredService<TelegramChannel>());

        return services;
    }
}
