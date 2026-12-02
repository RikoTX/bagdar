using Bagdar.Domain.Common;

namespace Bagdar.Domain.Conversations;

/// <summary>Переписка с одним клиентом в одном канале (9.2).</summary>
public sealed class Conversation : BusinessEntity
{
    public Guid CustomerId { get; set; }

    public Channel Channel { get; set; }

    /// <summary>Подключённый номер или аккаунт бизнеса, через который идёт переписка.</summary>
    public Guid ChannelAccountId { get; set; }

    /// <summary>Пауза агента: он только подсказывает продавцу и ничего не отправляет (HR-5.2.4).</summary>
    public bool AgentPaused { get; set; }

    /// <summary>Назначенный продавец. Null — диалог никому не назначен.</summary>
    public Guid? AssignedUserId { get; set; }

    /// <summary>Последнее сообщение клиента — от него считается 24-часовое окно WhatsApp (FR-206).</summary>
    public DateTimeOffset? LastCustomerMessageAt { get; set; }

    public DateTimeOffset LastMessageAt { get; set; }

    /// <summary>Сообщения клиента, которые ещё никто не открыл.</summary>
    public int UnreadCount { get; set; }

    /// <summary>Последний ответ в диалоге за клиентом — нужен ответ человека или агента (FR-207).</summary>
    public bool AwaitingReply { get; set; }

    /// <summary>Агент передал диалог человеку (FR-401): горячий лид, нет данных, возврат, жалоба, просьба позвать менеджера.</summary>
    public bool NeedsHuman { get; set; }

    /// <summary>Почему нужен человек — сводка для продавца (FR-402).</summary>
    public string? HandoffReason { get; set; }
}
