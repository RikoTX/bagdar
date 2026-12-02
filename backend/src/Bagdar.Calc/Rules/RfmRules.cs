namespace Bagdar.Calc.Rules;

/// <summary>RFM-группа клиента (8.3).</summary>
public enum RfmGroup
{
    /// <summary>Постоянный: R ≤ порога давности и F ≥ порога частоты.</summary>
    Loyal,

    /// <summary>Новый: R ≤ порога давности и F = 1.</summary>
    New,

    /// <summary>Уходящий: R больше порога ухода и F ≥ порога частоты.</summary>
    Lapsing,

    /// <summary>Всё остальное.</summary>
    Other,
}

/// <summary>Пороги RFM. Это параметры «предлагается»: хранятся в настройках бизнеса, не в коде.</summary>
/// <param name="ActiveMaxDays">R не больше этого — клиент активный (в ТЗ предлагается 60).</param>
/// <param name="LoyalMinPurchases">F не меньше этого — постоянный или уходящий (в ТЗ предлагается 3).</param>
/// <param name="LapsingAfterDays">R больше этого — клиент уходит (в ТЗ предлагается 90).</param>
public sealed record RfmSettings(int ActiveMaxDays, int LoyalMinPurchases, int LapsingAfterDays);

/// <summary>Клиент для RFM.</summary>
/// <param name="RecencyDays">R — дней с последней покупки.</param>
/// <param name="Frequency">F — число покупок.</param>
/// <param name="Monetary">M — сумма покупок, тенге. На группу не влияет, нужна для отчёта.</param>
public sealed record RfmCustomer(int RecencyDays, int Frequency, decimal Monetary);

/// <summary>Результат: группа и что предложить (null для «прочих»).</summary>
public sealed record RfmResult(RfmGroup Group, string? Suggestion);

/// <summary>RFM-группы. Правила проверяются по порядку, первое совпадение побеждает.</summary>
public static class RfmRules
{
    public static RfmResult Classify(RfmCustomer customer, RfmSettings settings)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfNegative(customer.RecencyDays);
        ArgumentOutOfRangeException.ThrowIfNegative(customer.Frequency);
        ArgumentOutOfRangeException.ThrowIfNegative(settings.ActiveMaxDays);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.LoyalMinPurchases, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.LapsingAfterDays, settings.ActiveMaxDays);

        var r = customer.RecencyDays;
        var f = customer.Frequency;

        if (r <= settings.ActiveMaxDays && f >= settings.LoyalMinPurchases)
        {
            return new RfmResult(RfmGroup.Loyal, "Ранний доступ к новинке");
        }

        if (r <= settings.ActiveMaxDays && f == 1)
        {
            return new RfmResult(RfmGroup.New, "Вторую покупку");
        }

        if (r > settings.LapsingAfterDays && f >= settings.LoyalMinPurchases)
        {
            return new RfmResult(RfmGroup.Lapsing, "Напоминание о себе");
        }

        return new RfmResult(RfmGroup.Other, null);
    }
}
