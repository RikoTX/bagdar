namespace Bagdar.Agent.CustomerReply;

/// <summary>
/// Тексты запроса согласия и разбор ответа клиента. Тексты фиксированные, без модели.
/// Язык при первом сообщении ещё неизвестен, поэтому запрос — сразу на русском и казахском.
/// </summary>
public static class ConsentTexts
{
    public const string AgreeButton = "Согласен / Келісемін";

    public const string RefuseButton = "Не согласен / Келіспеймін";

    private static readonly string[] Agree = ["согласен", "согласна", "келісемін", "согласен / келісемін"];

    private static readonly string[] Refuse =
        ["не согласен", "не согласна", "келіспеймін", "не согласен / келіспеймін", "отзываю согласие"];

    public static IReadOnlyList<string> Buttons { get; } = [AgreeButton, RefuseButton];

    public static string Request(string businessName) =>
        $"Вам отвечает ИИ-помощник «{businessName}». Чтобы позвать менеджера, напишите «менеджер».\n\n"
        + "Нужно ваше согласие: мы обрабатываем имя, телефон и переписку, чтобы ответить и оформить заказ, и можем написать вам. "
        + "Текст без имени и телефона обрабатывает зарубежный сервис ИИ. Отозвать согласие можно словами «отзываю согласие».\n\n"
        + "Келісіміңіз керек: жауап беру және тапсырысты рәсімдеу үшін атыңызды, телефоныңызды және хат алмасуды өңдейміз, "
        + "сізге хабарласа аламыз. Аты-жөні мен телефонсыз мәтінді шетелдік ЖИ қызметі өңдейді.";

    public static string Accepted(bool kazakh) =>
        kazakh ? "Рақмет, келісіміңіз сақталды." : "Спасибо, согласие сохранено.";

    public static string Refused(bool kazakh) =>
        kazakh
            ? "Түсіндік. Телефон мен атыңызды сұрамаймыз. Тауарлар туралы сұрай беріңіз."
            : "Понятно. Не будем спрашивать телефон и имя. Спрашивайте о товарах.";

    /// <summary>
    /// Ответ на запрос: true — согласен, false — отказ или отзыв, null — это не ответ.
    /// Только сообщение целиком: «не согласен с ценой» согласие не меняет.
    /// </summary>
    public static bool? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var value = text.Trim().TrimEnd('.', '!').Trim().ToLowerInvariant();
        return Agree.Contains(value) ? true : Refuse.Contains(value) ? false : null;
    }

    /// <summary>Клиент ответил по-казахски (кнопка с двумя языками считается русской).</summary>
    public static bool IsKazakh(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Trim().StartsWith("кел", StringComparison.OrdinalIgnoreCase);
    }
}
