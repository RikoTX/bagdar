using Bagdar.Domain.Common;

namespace Bagdar.Domain.Leads;

/// <summary>Статус лида (FR-303): ставит агент с объяснением, человек может поправить.</summary>
public enum LeadTemperature
{
    Hot,
    Warm,
    Cold,
}

/// <summary>Этап воронки (FR-304). Отказ — отдельный исход с обязательной причиной.</summary>
public enum LeadStage
{
    New,
    InDialog,
    HandedOff,
    Ordered,
    Paid,
    RepeatSale,
    Refused,
}

/// <summary>Клиент с интересом к покупке (9.2). Создаётся автоматически при первом сообщении (FR-301).</summary>
public sealed class Lead : BusinessEntity
{
    public Guid CustomerId { get; set; }

    public Guid ConversationId { get; set; }

    /// <summary>Кодовое слово публикации, по которому пришла заявка (FR-302). Null — источник неизвестен.</summary>
    public string? PromoCode { get; set; }

    /// <summary>Публикация — источник лида (FR-302, 9.2): по кодовому слову, ссылке из публикации или выбрана человеком.</summary>
    public Guid? PostId { get; set; }

    /// <summary>Источник поправил человек: сервер его больше не меняет.</summary>
    public bool SourceSetManually { get; set; }

    public string? Need { get; set; }

    public LeadTemperature? Temperature { get; set; }

    /// <summary>Объяснение статуса в одну строку (FR-303).</summary>
    public string? TemperatureReason { get; set; }

    public LeadStage Stage { get; set; }

    /// <summary>Сумма оплат в тенге (FR-305). Растёт с каждой отмеченной продажей.</summary>
    public long Amount { get; set; }

    public Guid? SellerUserId { get; set; }

    public string? NextStep { get; set; }

    public string? RefusalReason { get; set; }
}

/// <summary>Оплата или запись, отмеченная человеком (9.2, FR-305).</summary>
public sealed class Sale : BusinessEntity
{
    public Guid LeadId { get; set; }

    /// <summary>Сумма в тенге, больше нуля.</summary>
    public long Amount { get; set; }

    public DateOnly SoldOn { get; set; }

    public Guid MarkedByUserId { get; set; }
}
