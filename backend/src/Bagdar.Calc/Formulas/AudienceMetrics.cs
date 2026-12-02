namespace Bagdar.Calc.Formulas;

/// <summary>Вовлечённость аккаунта и оценка рынка (8.2): ER, TAM, SAM, SOM.</summary>
public static class AudienceMetrics
{
    /// <summary>ER = ((Лайки + Комментарии) / Посты) / Подписчики × 100 %.</summary>
    public static Metric EngagementRate(string id, CalcInput likes, CalcInput comments, CalcInput posts, CalcInput followers) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Percent,
            "ER = ((Лайки + Комментарии) / Посты) / Подписчики × 100%",
            [("Лайки", likes), ("Комментарии", comments), ("Посты", posts), ("Подписчики", followers)],
            v => (v[0] + v[1]) / v[2] / v[3] * 100,
            [(2, MetricLabels.NoPosts), (3, MetricLabels.NoFollowers)]);

    /// <summary>TAM = Покупатели × Покупок в год × Чек.</summary>
    public static Metric Tam(string id, CalcInput buyers, CalcInput purchasesPerYear, CalcInput averageCheck) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "TAM = Покупатели × Покупок в год × Чек",
            [("Покупатели", buyers), ("Покупок в год", purchasesPerYear), ("Чек", averageCheck)],
            v => v[0] * v[1] * v[2],
            []);

    /// <summary>SAM = TAM × d_SAM, где d_SAM — доля от 0 до 1.</summary>
    public static Metric Sam(string id, CalcInput tam, CalcInput samShare) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "SAM = TAM × d_SAM",
            [("TAM", tam), ("d_SAM", samShare)],
            v => v[0] * v[1],
            []);

    /// <summary>SOM = SAM × d_SOM, где d_SOM — доля от 0 до 1.</summary>
    public static Metric Som(string id, CalcInput sam, CalcInput somShare) =>
        MetricBuilder.Build(
            id,
            MetricUnit.Money,
            "SOM = SAM × d_SOM",
            [("SAM", sam), ("d_SOM", somShare)],
            v => v[0] * v[1],
            []);
}
