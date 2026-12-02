namespace Bagdar.Calc;

/// <summary>Версия формул. Входит в input_hash: смена формул снимает подтверждение со старых результатов (5.1).</summary>
public static class CalcVersion
{
    /// <summary>Увеличивать при любом изменении формул или правил раздела 8.</summary>
    public const string Formulas = "1";
}
