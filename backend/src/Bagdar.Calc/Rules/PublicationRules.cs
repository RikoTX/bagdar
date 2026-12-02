namespace Bagdar.Calc.Rules;

/// <summary>Предлагаемое решение по публикации (8.3). Решение всегда принимает маркетолог.</summary>
public enum PublicationDecisionKind
{
    /// <summary>R-NODATA: продаж меньше минимума, вывод не делаем.</summary>
    NotEnoughData,

    /// <summary>R-STOP: CPA выше прибыли с клиента несколько циклов подряд.</summary>
    Stop,

    /// <summary>R-SCALE: CPA ниже прибыли с продажи, и результат повторился.</summary>
    Scale,

    /// <summary>R-SCALE после первого хорошего цикла: повторить и проверить.</summary>
    RepeatAndCheck,

    /// <summary>R-FIX: просмотры есть, а заявок мало.</summary>
    Fix,

    /// <summary>Ни одно правило не сработало: наблюдаем дальше.</summary>
    Observe,
}

/// <summary>
/// Параметры правил. Все «предлагается»: хранятся в настройках бизнеса, не в коде.
/// </summary>
/// <param name="MinSales">min_sales: меньше этого — мало данных (в ТЗ предлагается 3).</param>
/// <param name="StopCycles">stop_cycles: сколько циклов подряд CPA выше прибыли, чтобы предложить остановить (3).</param>
/// <param name="ScaleCycles">scale_cycles: сколько циклов подряд CPA ниже прибыли, чтобы предложить масштабировать (2).</param>
/// <param name="MinLeadsPer1000Views">Порог R-FIX: заявок на 1000 просмотров. Задаёт маркетолог; null — правило не проверяется.</param>
public sealed record PublicationRuleSettings(int MinSales, int StopCycles, int ScaleCycles, decimal? MinLeadsPer1000Views);

/// <summary>Один цикл публикации (один недельный отчёт).</summary>
/// <param name="Spend">Расходы, тенге.</param>
/// <param name="Leads">Заявки.</param>
/// <param name="Sales">Продажи.</param>
/// <param name="Views">Просмотры; null — не известны.</param>
public sealed record PublicationCycle(decimal Spend, int Leads, int Sales, long? Views);

/// <summary>Предложение системы: код правила (null, если ни одно не сработало), решение и причина.</summary>
public sealed record PublicationDecision(string? RuleCode, PublicationDecisionKind Kind, string Reason, IReadOnlyList<string> Warnings);

/// <summary>Правила решений по публикации. Проверяются по порядку: R-NODATA, R-STOP, R-SCALE, R-FIX.</summary>
public static class PublicationRules
{
    public const string RuleNoData = "R-NODATA";
    public const string RuleStop = "R-STOP";
    public const string RuleScale = "R-SCALE";
    public const string RuleFix = "R-FIX";

    public const string LtvCoversWarning =
        "CPA выше прибыли с первой продажи, но ниже LTV: окупается за счёт повторных покупок";

    /// <summary>Предложить решение по истории циклов.</summary>
    /// <param name="cycles">Циклы от старого к новому. Последний — текущий.</param>
    /// <param name="profitPerSale">Прибыль с продажи (предельный CPA первой продажи), тенге.</param>
    /// <param name="ltv">LTV по прибыли, если клиенты покупают повторно; иначе null.</param>
    /// <param name="settings">Параметры правил из настроек бизнеса.</param>
    public static PublicationDecision Decide(
        IReadOnlyList<PublicationCycle> cycles,
        decimal profitPerSale,
        decimal? ltv,
        PublicationRuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(cycles);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfZero(cycles.Count);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.MinSales, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.StopCycles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ScaleCycles, 1);

        var current = cycles[^1];
        if (current.Sales < settings.MinSales)
        {
            return new PublicationDecision(RuleNoData, PublicationDecisionKind.NotEnoughData,
                "Мало данных: продаж меньше минимума. Вывод не делаем, наблюдаем", []);
        }

        // Прибыль с клиента: при повторных покупках — LTV, иначе прибыль с первой продажи.
        var profitPerCustomer = ltv is { } l && l > profitPerSale ? l : profitPerSale;
        var warnings = new List<string>();
        var currentCpa = current.Spend / current.Sales;
        if (ltv is not null && currentCpa > profitPerSale && currentCpa <= profitPerCustomer)
        {
            warnings.Add(LtvCoversWarning);
        }

        var stopStreak = TrailingStreak(cycles, settings.MinSales, cpa => cpa > profitPerCustomer);
        if (stopStreak >= settings.StopCycles)
        {
            return new PublicationDecision(RuleStop, PublicationDecisionKind.Stop,
                "CPA выше прибыли с клиента несколько циклов подряд — предложить остановить", warnings);
        }

        var scaleStreak = TrailingStreak(cycles, settings.MinSales, cpa => cpa < profitPerSale);
        if (scaleStreak >= settings.ScaleCycles)
        {
            return new PublicationDecision(RuleScale, PublicationDecisionKind.Scale,
                "CPA ниже прибыли с продажи, и результат повторился — предложить масштабировать", warnings);
        }

        if (scaleStreak > 0)
        {
            return new PublicationDecision(RuleScale, PublicationDecisionKind.RepeatAndCheck,
                "CPA ниже прибыли с продажи — повторить и проверить", warnings);
        }

        if (settings.MinLeadsPer1000Views is { } threshold && current.Views is { } views && views > 0
            && current.Leads * 1000m / views < threshold)
        {
            return new PublicationDecision(RuleFix, PublicationDecisionKind.Fix,
                "Просмотры есть, а заявок мало: проверить оффер, первые секунды, скорость ответа", warnings);
        }

        return new PublicationDecision(null, PublicationDecisionKind.Observe,
            "Явного вывода нет — наблюдаем следующий цикл", warnings);
    }

    /// <summary>Сколько последних циклов подряд с достаточными продажами выполняют условие по CPA.</summary>
    private static int TrailingStreak(IReadOnlyList<PublicationCycle> cycles, int minSales, Func<decimal, bool> condition)
    {
        var streak = 0;
        for (var i = cycles.Count - 1; i >= 0; i--)
        {
            var cycle = cycles[i];
            if (cycle.Sales < minSales || !condition(cycle.Spend / cycle.Sales))
            {
                break;
            }

            streak++;
        }

        return streak;
    }
}
