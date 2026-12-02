using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Бизнес и его настройки (9.1, 6.1). Деньги — в целых тенге.</summary>
public sealed class Business : Entity
{
    public required string Name { get; set; }

    public string? Niche { get; set; }

    public string? City { get; set; }

    /// <summary>Номер WhatsApp в формате +77001234567.</summary>
    public string? WhatsAppNumber { get; set; }

    /// <summary>Имя аккаунта Instagram без @.</summary>
    public string? InstagramUsername { get; set; }

    /// <summary>Имя аккаунта или бота Telegram без @.</summary>
    public string? TelegramUsername { get; set; }

    /// <summary>График работы в JSON: семь дней недели с часами работы или выходным.</summary>
    public string? ScheduleJson { get; set; }

    public string? Delivery { get; set; }

    public string? Payment { get; set; }

    /// <summary>Как агент обращается к клиентам.</summary>
    public BusinessTone? Tone { get; set; }

    /// <summary>Языки общения с клиентами: ru, kk.</summary>
    public List<string> Languages { get; set; } = [];

    /// <summary>
    /// Когда менялось каждое поле профиля (FR-106), в JSON: имя поля → время изменения.
    /// По этим датам агент ссылается на поле как на источник.
    /// </summary>
    public string? FieldUpdatedAtJson { get; set; }

    /// <summary>Постоянные расходы в месяц, тенге.</summary>
    public long? FixedCostsMonthly { get; set; }

    /// <summary>Этап самостоятельности агента: 1–3.</summary>
    public int AutonomyStage { get; set; } = 1;

    /// <summary>Владелец выключил агента для всего бизнеса: он не готовит черновики и не отвечает, клиентам отвечают люди.</summary>
    public bool AgentOff { get; set; }

    /// <summary>Параметры правил из 8.3.3. Пока не согласованы — null.</summary>
    public int? MinSales { get; set; }

    public int? StopCycles { get; set; }

    public int? ScaleCycles { get; set; }

    /// <summary>Лимит расходов на платные сообщения в месяц, тенге (NFR-12).</summary>
    public long? MessagesSpendLimitMonthly { get; set; }

    /// <summary>Лимит расходов на запросы к ИИ в месяц, тенге (NFR-12).</summary>
    public long? AiSpendLimitMonthly { get; set; }
}
