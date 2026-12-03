namespace Bagdar.Api.Inbox;

/// <summary>Подсказки продавцу (appsettings: Hints).</summary>
public sealed class HintsOptions
{
    public const string SectionName = "Hints";

    /// <summary>Через сколько часов без ответа клиента показывать ситуацию «Молчит» (FR-405). В ТЗ срока нет — задаётся здесь.</summary>
    public int SilentAfterHours { get; set; }

    /// <summary>Сколько последних ответов агента показывать в сводке продавцу (FR-402).</summary>
    public int AgentAnswersInSummary { get; set; }
}
