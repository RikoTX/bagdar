namespace Bagdar.Domain.Conversations;

/// <summary>Почему агент передал диалог продавцу (FR-401). От причины зависит рекомендуемый следующий шаг (FR-402).</summary>
public enum HandoffKind
{
    /// <summary>Горячий лид: спрашивает про оплату, наличие, доставку, готов купить.</summary>
    HotLead,

    /// <summary>Ответа нет в базе бизнеса.</summary>
    MissingData,

    /// <summary>Клиент просит человека или менеджера.</summary>
    AskedHuman,

    Refund,

    Health,

    Dispute,

    Complaint,

    /// <summary>Агент недоступен или не смог ответить по данным бизнеса.</summary>
    AgentFailed,

    /// <summary>Нужен человек, причина другая.</summary>
    Other,
}

/// <summary>Ситуация в диалоге для подсказки продавцу (FR-405).</summary>
public enum SalesSituation
{
    /// <summary>Спросили цену.</summary>
    PriceAsked,

    /// <summary>«Дорого».</summary>
    TooExpensive,

    /// <summary>«Подумаю».</summary>
    ThinkingItOver,

    /// <summary>Клиент молчит после ответа бизнеса.</summary>
    Silent,

    /// <summary>Готов купить.</summary>
    ReadyToBuy,
}
