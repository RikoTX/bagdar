using Bagdar.Calc.Rules;

namespace Bagdar.Api.Sales;

/// <summary>
/// Пороги RFM-групп (8.3). В ТЗ они «предлагаются» (60, 3, 90), поэтому задаются в конфигурации, а не в коде.
/// </summary>
public sealed class RfmOptions
{
    public const string SectionName = "Rfm";

    /// <summary>R не больше этого — клиент активный.</summary>
    public int ActiveMaxDays { get; set; }

    /// <summary>F не меньше этого — постоянный или уходящий.</summary>
    public int LoyalMinPurchases { get; set; }

    /// <summary>R больше этого — клиент уходит.</summary>
    public int LapsingAfterDays { get; set; }

    public RfmSettings ToSettings() => new(ActiveMaxDays, LoyalMinPurchases, LapsingAfterDays);

    public bool IsValid() => ActiveMaxDays >= 0 && LoyalMinPurchases >= 2 && LapsingAfterDays >= ActiveMaxDays;
}
