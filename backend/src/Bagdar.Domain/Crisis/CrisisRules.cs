using System.Globalization;
using System.Text.RegularExpressions;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Members;

namespace Bagdar.Domain.Crisis;

/// <summary>Шаг из FR-1303: название, срок от открытия инцидента (null — без фиксированного срока), когда наступает и что делает агент.</summary>
public sealed record StepDefinition(int Number, string Title, TimeSpan? Due, string DueText, string AgentRole);

/// <summary>Уровень из таблицы FR-1304: пример, действие и срок (срок в ТЗ — «предлагается», здесь только подпись).</summary>
public sealed record LevelDefinition(IncidentLevel Level, string Title, string Example, string Action, string DueText);

/// <summary>Стратегия ответа по типу вины (SCCT, FR-1304) и шаблон заявления, который ей соответствует.</summary>
public sealed record FaultStrategy(FaultType FaultType, string Title, string Strategy, StatementTemplate RecommendedTemplate);

/// <summary>Шаблон заявления (FR-1305): текст с полями в квадратных скобках, на русском и казахском (шаг 5).</summary>
public sealed record TemplateDefinition(StatementTemplate Template, string Title, string Text, string KazakhText);

/// <summary>Почему заявление нельзя утвердить (FR-1306).</summary>
public enum StatementProblem
{
    None,

    /// <summary>Осталось поле в скобках, не заполненное фактом.</summary>
    PlaceholderUnfilled,

    /// <summary>Опровержение и извинение за одно и то же в одном тексте.</summary>
    MixedStrategy,

    /// <summary>Запрет FR-1307: фальшивые отзывы или удаление честной критики.</summary>
    Forbidden,
}

/// <summary>
/// Правила кризисного центра (6.13): 10 шагов со сроками, уровни, стратегии по типу вины, три шаблона заявлений,
/// проверка заявления перед утверждением и срок уведомления органа при утечке данных. Только функции, без базы.
/// </summary>
public static partial class CrisisRules
{
    public static IReadOnlyList<StepDefinition> Steps { get; } =
    [
        new(1, "Остановить вред", TimeSpan.Zero, "сразу", "Напоминает остановить рекламу и плановые посты"),
        new(2, "Защитить людей", TimeSpan.Zero, "сразу", "Готовит предупреждение, что делать пострадавшим"),
        new(3, "Собрать факты", TimeSpan.FromMinutes(30), "30 минут", "Задаёт вопросы: что, когда, где, кто пострадал, какие доказательства"),
        new(4, "Определить вину и уровень", null, "после фактов", "Предлагает тип вины и уровень с объяснением, руководитель утверждает"),
        new(5, "Первое заявление", TimeSpan.FromHours(1), "до 1 часа", "Готовит черновик заявления, утверждает руководитель"),
        new(6, "Связаться с пострадавшими", TimeSpan.FromHours(24), "до 24 часов", "Ведёт список и пишет личные тексты"),
        new(7, "Исправить причину", TimeSpan.FromDays(7), "1–7 дней", "Даёт чек-лист и напоминает"),
        new(8, "Показать, что сделано", null, "после исправления", "Пишет отчёт для клиентов"),
        new(9, "Следить за репутацией", TimeSpan.FromDays(30), "30 дней", "Считает жалобы, негатив, скорость ответа, повторы"),
        new(10, "Разбор", null, "в конце", "Готовит итог и правки инструкции, человек утверждает новую версию"),
    ];

    public static IReadOnlyList<LevelDefinition> Levels { get; } =
    [
        new(IncidentLevel.Green, "Зелёный", "«Дорого», обычный вопрос", "Ответ по шаблону", "В течение дня"),
        new(IncidentLevel.Yellow, "Жёлтый", "Жалоба на товар или сервис", "Извиниться за неудобство, разобраться лично", "До 1 часа"),
        new(IncidentLevel.Red, "Красный", "Вред здоровью, утечка данных, вирусный скандал", "Руководитель и юрист, заявление и обновления", "Первое заявление до 1 часа"),
        new(IncidentLevel.Watch, "Наблюдение", "Спам, провокация без претензии", "Зафиксировать, публично не отвечать", "Решает человек"),
    ];

    public static IReadOnlyList<FaultStrategy> Strategies { get; } =
    [
        new(FaultType.Rumor, "Ложный слух", "Опровергнуть доказательствами", StatementTemplate.Refuted),
        new(FaultType.Victim, "Бизнес сам пострадал", "Информировать и поддержать людей", StatementTemplate.UnderReview),
        new(FaultType.AccidentFirst, "Случайный сбой, впервые", "Объяснить обстоятельства и помочь", StatementTemplate.UnderReview),
        new(FaultType.AccidentRepeat, "Сбой повторяется или плохая репутация", "Извиниться и компенсировать", StatementTemplate.FaultConfirmed),
        new(FaultType.OurFault, "Ошибка сотрудника или нарушение", "Признать, извиниться, исправить, компенсировать", StatementTemplate.FaultConfirmed),
        new(FaultType.Unknown, "Вина не установлена", "Не признавать и не отрицать: «идёт проверка» и время следующего обновления", StatementTemplate.UnderReview),
    ];

    public static IReadOnlyList<TemplateDefinition> Templates { get; } =
    [
        new(
            StatementTemplate.UnderReview,
            "Идёт проверка",
            "Мы знаем о ситуации: [что произошло]. Сейчас мы проверяем, что случилось, и сообщим результат. "
            + "Следующее обновление — [дата и время обновления]. Если вас это коснулось, напишите нам: [контакт].",
            "Біз жағдай туралы білеміз: [что произошло]. Қазір не болғанын тексеріп жатырмыз және нәтижесін хабарлаймыз. "
            + "Келесі жаңарту — [дата и время обновления]. Егер бұл сізге қатысты болса, бізге жазыңыз: [контакт]."),
        new(
            StatementTemplate.FaultConfirmed,
            "Наша вина подтверждена",
            "Мы проверили ситуацию: [что произошло]. Это наша ошибка, приносим извинения. Что мы уже сделали: [действия]. "
            + "Для тех, кого это коснулось: [решение для пострадавших]. Чтобы это не повторилось: [меры]. Связаться с нами: [контакт].",
            "Біз жағдайды тексердік: [что произошло]. Бұл біздің қатеміз, кешірім сұраймыз. Біз не істедік: [действия]. "
            + "Бұл жағдай қатысты болғандар үшін: [решение для пострадавших]. Қайталанбауы үшін: [меры]. Бізбен байланыс: [контакт]."),
        new(
            StatementTemplate.Refuted,
            "Слух не подтвердился",
            "Мы проверили сообщения о том, что [о чём]. Это не подтвердилось: [факты и доказательства]. "
            + "Если у вас остались вопросы, напишите нам: [контакт].",
            "Біз [о чём] туралы хабарларды тексердік. Бұл расталмады: [факты и доказательства]. "
            + "Сұрақтарыңыз болса, бізге жазыңыз: [контакт]."),
    ];

    /// <summary>Срок шага от момента открытия инцидента. Null — у шага нет фиксированного срока.</summary>
    public static DateTimeOffset? StepDueAt(int number, DateTimeOffset openedAt) =>
        Steps.Single(s => s.Number == number).Due is { } due ? openedAt + due : null;

    /// <summary>
    /// Срок уведомления уполномоченного органа при утечке персональных данных (FR-1308): один рабочий день
    /// с момента, когда утечку отметили. Суббота и воскресенье в поясе бизнеса не считаются. Праздники пока не учитываются.
    /// </summary>
    public static DateTimeOffset AuthorityNotifyDueAt(DateTimeOffset detectedAt, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = TimeZoneInfo.ConvertTime(detectedAt, zone);
        var due = local.AddDays(1);
        while (due.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            due = due.AddDays(1);
        }

        return due.ToUniversalTime();
    }

    /// <summary>
    /// Заполнить шаблон фактами из карточки инцидента (FR-1305). Поле без факта остаётся в скобках —
    /// агент ничего не придумывает, утвердить такой текст нельзя (FR-1306).
    /// </summary>
    public static string Fill(StatementTemplate template, IReadOnlyDictionary<string, string?> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var definition = Templates.Single(t => t.Template == template);
        return FillText(definition.Text, facts);
    }

    /// <summary>Черновик на двух языках (шаг 5): русский текст, затем казахский. Поля заполняются одними и теми же фактами.</summary>
    public static string FillBilingual(StatementTemplate template, IReadOnlyDictionary<string, string?> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var definition = Templates.Single(t => t.Template == template);
        return FillText(definition.Text, facts) + "\n\nҚазақша:\n" + FillText(definition.KazakhText, facts);
    }

    private static string FillText(string text, IReadOnlyDictionary<string, string?> facts)
    {
        return Placeholder().Replace(text, m => facts.GetValueOrDefault(m.Groups[1].Value) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : m.Value);
    }

    /// <summary>
    /// Факты карточки инцидента для полей шаблонов (FR-1306). Других источников нет: чего нет в карточке,
    /// того нет и в заявлении. Время обновления показывается в поясе бизнеса.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Facts(Incident incident, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(zone);
        return new Dictionary<string, string?>
        {
            ["что произошло"] = incident.What,
            ["о чём"] = incident.What,
            ["контакт"] = incident.Contact,
            ["дата и время обновления"] = incident.NextUpdateAt is { } next
                ? TimeZoneInfo.ConvertTime(next, zone).ToString("d MMMM yyyy, HH:mm", Russian)
                : null,
            ["действия"] = incident.ActionsTaken,
            ["решение для пострадавших"] = incident.Remedy,
            ["меры"] = incident.Measures,
            ["факты и доказательства"] = incident.Evidence,
        };
    }

    /// <summary>
    /// Черновик заявления (FR-1305, AC-06): action_request crisis_statement в статусе proposed.
    /// Без диалога и без отправки — система заявление не публикует (FR-1307).
    /// </summary>
    public static ActionRequest ProposeStatement(Incident incident, StatementTemplate template, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(incident);
        var definition = Templates.Single(t => t.Template == template);
        return new ActionRequest
        {
            Type = ActionType.CrisisStatement,
            Status = ActionStatus.Proposed,
            IncidentId = incident.Id,
            Template = template,
            DraftText = FillBilingual(template, Facts(incident, zone)),
            Reason = $"Кризисное заявление «{definition.Title}»: утверждает только владелец",
        };
    }

    /// <summary>Кто утверждает кризисное заявление и уровень инцидента: только владелец, на любом этапе (таблица 5.2).</summary>
    public static bool MayApprove(BusinessRole role) => role == BusinessRole.Owner;

    /// <summary>Поля в скобках, которые остались в тексте.</summary>
    public static IReadOnlyList<string> UnfilledPlaceholders(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return [.. Placeholder().Matches(text).Select(m => m.Value).Distinct()];
    }

    /// <summary>
    /// Проверка текста перед утверждением (FR-1306): все поля заполнены, опровержение и извинение не смешаны.
    /// </summary>
    public static StatementProblem Check(StatementTemplate template, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (UnfilledPlaceholders(text).Count > 0)
        {
            return StatementProblem.PlaceholderUnfilled;
        }

        if (CrisisAssistant.ForbiddenPhrase(text) is not null)
        {
            return StatementProblem.Forbidden;
        }

        return template switch
        {
            StatementTemplate.Refuted when Apology().IsMatch(text) => StatementProblem.MixedStrategy,
            StatementTemplate.FaultConfirmed when Denial().IsMatch(text) => StatementProblem.MixedStrategy,
            _ => StatementProblem.None,
        };
    }

    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"извин|просим прощения|приносим свои извинения|кешірім|кешіріңіз", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Apology();

    [GeneratedRegex(@"не подтверди|слух|ложн|неправда|не соответствует действительности|расталмады|жалған", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Denial();
}
