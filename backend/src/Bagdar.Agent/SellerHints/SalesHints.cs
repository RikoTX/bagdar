using System.Globalization;
using System.Text.RegularExpressions;
using Bagdar.Domain.Conversations;

namespace Bagdar.Agent.SellerHints;

/// <summary>Поле в квадратных скобках и его значение из базы. Null — в базе значения нет, поле остаётся пустым (FR-406).</summary>
public sealed record HintField(string Name, string? Value);

/// <summary>
/// Вариант фразы для продавца. Template — фраза с полями в скобках, Text — с подставленными значениями;
/// незаполненное поле остаётся в тексте как [имя], продавец дописывает его сам.
/// </summary>
public sealed record HintPhrase(string Template, string Text, IReadOnlyList<HintField> Fields);

/// <summary>Подсказка продавцу (FR-404): ситуация, совет и варианты фразы.</summary>
public sealed record SituationHint(SalesSituation Situation, string Title, string Advice, IReadOnlyList<HintPhrase> Phrases);

/// <summary>Факты из базы для полей подсказки: товар, о котором говорит клиент. Адреса клиента в базе нет.</summary>
public sealed record HintFacts(string? Product, long? Price);

/// <summary>
/// Подсказки продавцу для пяти ситуаций из FR-405. Совет и фраза — из таблицы ТЗ, поля подставляются только из базы (FR-406):
/// агент не придумывает цену, товар или адрес.
/// </summary>
public static partial class SalesHints
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    private static readonly (SalesSituation Situation, string Title, string Advice, string[] Phrases)[] Table =
    [
        (SalesSituation.PriceAsked, "Спросили цену", "Назвать цену из базы и уточнить потребность", ["Цена [сумма]. Для какого случая подбираете?"]),
        (SalesSituation.TooExpensive, "«Дорого»", "Выяснить, с чем сравнивают, предложить вариант из базы", ["Подскажите, с чем сравниваете?"]),
        (SalesSituation.ThinkingItOver, "«Подумаю»", "Узнать, что мешает, договориться о связи", ["Что осталось непонятным? Когда удобно вернуться к разговору?"]),
        (SalesSituation.Silent, "Молчит", "Одно напоминание в разрешённое окно", ["Вариант ещё интересен?"]),
        (SalesSituation.ReadyToBuy, "Готов купить", "Подтвердить товар, сумму, оплату, доставку", ["Проверим заказ: [товар], [сумма], [адрес]. Верно?"]),
    ];

    /// <summary>Все пять ситуаций в порядке таблицы FR-405.</summary>
    public static IReadOnlyList<SalesSituation> Situations { get; } = [.. Table.Select(t => t.Situation)];

    public static SituationHint Build(SalesSituation situation, HintFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var row = Table.Single(t => t.Situation == situation);
        return new SituationHint(situation, row.Title, row.Advice, [.. row.Phrases.Select(p => Fill(p, facts))]);
    }

    /// <summary>
    /// Клиент молчит: последнее слово за бизнесом, прошло не меньше <paramref name="silentAfter"/>, напоминания ещё не было
    /// (после сообщения клиента бизнес написал один раз) и окно ответа открыто.
    /// </summary>
    public static bool IsSilent(DateTimeOffset? lastBusinessMessageAt, int businessMessagesSinceCustomer, bool lastWordIsBusiness, bool windowOpen, DateTimeOffset now, TimeSpan silentAfter) =>
        lastWordIsBusiness
        && windowOpen
        && businessMessagesSinceCustomer == 1
        && lastBusinessMessageAt is { } last
        && now - last >= silentAfter;

    /// <summary>
    /// Рекомендуемый следующий шаг продавцу по причине передачи (FR-402). Возврат, здоровье и спор решает только человек (5.2),
    /// по жалобе — разобраться лично и при необходимости открыть инцидент (FR-1301).
    /// </summary>
    public static string NextStep(HandoffKind kind) => kind switch
    {
        HandoffKind.HotLead => "Подтвердить товар, сумму, оплату и доставку и оформить заказ",
        HandoffKind.MissingData => "Найти недостающие данные и ответить клиенту: в базе бизнеса ответа нет",
        HandoffKind.AskedHuman => "Ответить клиенту лично: он просит менеджера",
        HandoffKind.Refund or HandoffKind.Health or HandoffKind.Dispute => "Разобраться и ответить лично: такие вопросы решает только человек",
        HandoffKind.Complaint => "Разобраться в жалобе и ответить лично. Если жалоба серьёзная — открыть инцидент в кризисном центре",
        _ => "Ответить клиенту вручную",
    };

    private static HintPhrase Fill(string template, HintFacts facts)
    {
        var fields = new List<HintField>();
        var text = Placeholder().Replace(template, m =>
        {
            var name = m.Groups[1].Value;
            var value = name switch
            {
                "сумма" => facts.Price is { } price ? price.ToString("#,0", Ru) + " ₸" : null,
                "товар" => facts.Product,
                _ => null,
            };
            fields.Add(new HintField(name, value));
            return value ?? m.Value;
        });
        return new HintPhrase(template, text, fields);
    }

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex Placeholder();
}
