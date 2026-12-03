using Bagdar.Domain.Common;

namespace Bagdar.Domain.Playbooks;

/// <summary>Вид инструкции (9.4): продажи или кризис.</summary>
public enum PlaybookType
{
    Sales,
    Crisis,
}

/// <summary>Состояние версии инструкции.</summary>
public enum PlaybookStatus
{
    /// <summary>Предложена (владельцем или маркетологом), ещё не действует.</summary>
    Proposed,

    /// <summary>Действует: по ней работает агент. Активной может быть только одна версия каждого вида.</summary>
    Active,

    /// <summary>Была активной раньше, заменена новой версией.</summary>
    Archived,
}

/// <summary>
/// Версия инструкции продаж или кризиса (9.4, 7.6): пронумерованные пункты, кто предложил и кто утвердил.
/// Версии не меняются: правка — это новая версия. Утверждает (активирует) только владелец (таблица 3).
/// </summary>
public sealed class Playbook : BusinessEntity
{
    public PlaybookType Type { get; set; }

    /// <summary>Номер версии внутри вида: 1, 2, 3…</summary>
    public int Version { get; set; }

    /// <summary>Пункты по порядку: пункт N — элемент N-1.</summary>
    public List<string> Items { get; set; } = [];

    /// <summary>Что изменилось в этой версии.</summary>
    public string? Note { get; set; }

    public PlaybookStatus Status { get; set; }

    public Guid? ProposedByUserId { get; set; }

    public Guid? ActivatedByUserId { get; set; }

    public DateTimeOffset? ActivatedAt { get; set; }
}
