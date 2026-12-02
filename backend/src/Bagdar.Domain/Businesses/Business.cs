using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Бизнес и его настройки (9.1, 6.1). Деньги — в целых тенге.</summary>
public sealed class Business : Entity
{
    public required string Name { get; set; }

    public string? Niche { get; set; }

    public string? City { get; set; }

    public string? WhatsAppNumber { get; set; }

    /// <summary>График работы в JSON.</summary>
    public string? ScheduleJson { get; set; }

    public string? Delivery { get; set; }

    public string? Payment { get; set; }

    public string? Tone { get; set; }

    public List<string> Languages { get; set; } = [];

    /// <summary>Постоянные расходы в месяц, тенге.</summary>
    public long? FixedCostsMonthly { get; set; }

    /// <summary>Этап самостоятельности агента: 1–3.</summary>
    public int AutonomyStage { get; set; } = 1;

    /// <summary>Параметры правил из 8.3.3. Пока не согласованы — null.</summary>
    public int? MinSales { get; set; }

    public int? StopCycles { get; set; }

    public int? ScaleCycles { get; set; }

    /// <summary>Лимит расходов на платные сообщения в месяц, тенге (NFR-12).</summary>
    public long? MessagesSpendLimitMonthly { get; set; }

    /// <summary>Лимит расходов на запросы к ИИ в месяц, тенге (NFR-12).</summary>
    public long? AiSpendLimitMonthly { get; set; }
}
