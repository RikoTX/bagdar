namespace Bagdar.Calc.Rules;

/// <summary>Решение по партнёру (8.3, FR-802).</summary>
public enum PartnerDecision
{
    /// <summary>Сумма от 8 — предложить коллаборацию.</summary>
    Propose,

    /// <summary>Сумма 5–7 — проверить.</summary>
    Check,

    /// <summary>Сумма меньше 5 — пропустить.</summary>
    Skip,

    /// <summary>Прямой конкурент («не конкурент» = 0) — исключить при любой сумме.</summary>
    Exclude,
}

/// <summary>Оценка партнёра по пяти критериям FR-801, каждый 0–2 балла.</summary>
public sealed record PartnerScores(int SharedAudience, int NotCompetitor, int SameCity, int Engagement, int Reputation);

/// <summary>Итог оценки партнёра: сумма из 10 и решение.</summary>
public sealed record PartnerEvaluation(int Total, PartnerDecision Decision);

/// <summary>Решение по партнёрам считает код, а не ИИ.</summary>
public static class PartnerRules
{
    public const int MaxCriterionScore = 2;
    public const int ProposeFrom = 8;
    public const int CheckFrom = 5;

    public static PartnerEvaluation Evaluate(PartnerScores scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        int[] all = [scores.SharedAudience, scores.NotCompetitor, scores.SameCity, scores.Engagement, scores.Reputation];
        foreach (var score in all)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(score);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(score, MaxCriterionScore);
        }

        var total = all.Sum();
        var decision = scores.NotCompetitor == 0
            ? PartnerDecision.Exclude
            : total >= ProposeFrom
                ? PartnerDecision.Propose
                : total >= CheckFrom
                    ? PartnerDecision.Check
                    : PartnerDecision.Skip;

        return new PartnerEvaluation(total, decision);
    }
}
