using System.Text.RegularExpressions;

namespace Bagdar.Domain.Crisis;

/// <summary>Предложение агента по шагу 4 (FR-1302): уровень и тип вины с объяснением. Утверждает человек.</summary>
public sealed record IncidentSuggestion(IncidentLevel Level, FaultType FaultType, string Reason);

/// <summary>Пункт подсказки шага: текст и, если его можно проверить по карточке, выполнен ли он.</summary>
public sealed record AssistCheck(string Text, bool? Done);

/// <summary>Что агент даёт на шаге (FR-1303): пункты чек-листа и готовый текст, если он нужен.</summary>
public sealed record StepAssist(int Number, IReadOnlyList<AssistCheck> Checks, string? Text);

/// <summary>Счётчики репутации (шаг 9): жалобы, недовольные клиенты, скорость ответа, повторные инциденты.</summary>
public sealed record ReputationCounters(int Complaints, int UnhappyCustomers, double? MedianReplyMinutes);

/// <summary>
/// Помощник кризисного центра без ИИ: правила по ключевым словам и шаблоны. Берёт только факты из карточки
/// (FR-1307: ничего не придумывает), поля без фактов оставляет в скобках.
/// </summary>
public static partial class CrisisAssistant
{
    /// <summary>
    /// Уровень и тип вины по фактам карточки (шаг 4). Красный — вред здоровью, утечка, скандал;
    /// наблюдение — спам и провокации; жёлтый — жалоба; зелёный — обычный вопрос.
    /// </summary>
    public static IncidentSuggestion Suggest(Incident incident)
    {
        ArgumentNullException.ThrowIfNull(incident);
        var text = string.Join(' ', incident.Title, incident.What, incident.WhoAffected, incident.Where);
        var evidence = string.Join(' ', incident.Evidence, incident.ActionsTaken, incident.What);
        var reasons = new List<string>();

        IncidentLevel level;
        if (incident.DataBreach)
        {
            level = IncidentLevel.Red;
            reasons.Add("отмечена утечка персональных данных");
        }
        else if (First(RedWords(), text) is { } red)
        {
            level = IncidentLevel.Red;
            reasons.Add($"в фактах есть «{red}» — вред здоровью, утечка или скандал");
        }
        else if (First(WatchWords(), text) is { } watch)
        {
            level = IncidentLevel.Watch;
            reasons.Add($"в фактах есть «{watch}» — похоже на спам или провокацию");
        }
        else if (First(YellowWords(), text) is { } yellow)
        {
            level = IncidentLevel.Yellow;
            reasons.Add($"в фактах есть «{yellow}» — жалоба на товар или сервис");
        }
        else
        {
            level = IncidentLevel.Green;
            reasons.Add("признаков жалобы или вреда в фактах нет");
        }

        FaultType fault;
        if (First(RumorWords(), evidence) is { } rumor)
        {
            fault = FaultType.Rumor;
            reasons.Add($"в доказательствах «{rumor}» — сообщение не подтвердилось");
        }
        else if (First(VictimWords(), evidence) is { } victim)
        {
            fault = FaultType.Victim;
            reasons.Add($"«{victim}» — бизнес сам пострадал");
        }
        else if (First(OurFaultWords(), evidence) is { } ours)
        {
            fault = FaultType.OurFault;
            reasons.Add($"«{ours}» — ошибка сотрудника или нарушение");
        }
        else if (First(RepeatWords(), evidence) is { } repeat)
        {
            fault = FaultType.AccidentRepeat;
            reasons.Add($"«{repeat}» — сбой повторяется");
        }
        else if (First(AccidentWords(), evidence) is { } accident)
        {
            fault = FaultType.AccidentFirst;
            reasons.Add($"«{accident}» — случайный сбой");
        }
        else
        {
            fault = FaultType.Unknown;
            reasons.Add(string.IsNullOrWhiteSpace(incident.Evidence)
                ? "доказательств нет — вина не установлена, отвечаем «идёт проверка»"
                : "по доказательствам вина не ясна — отвечаем «идёт проверка»");
        }

        return new IncidentSuggestion(level, fault, string.Join("; ", reasons));
    }

    /// <summary>Подсказки к шагам 1–3, 7, 8 и 10. Шаги 4–6 и 9 считаются отдельно: им нужны данные бизнеса.</summary>
    public static IReadOnlyList<StepAssist> Steps(Incident incident, IReadOnlyList<IncidentStep> steps, IReadOnlyList<string> activeCampaigns, int plannedPosts)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentNullException.ThrowIfNull(activeCampaigns);
        var facts = new Dictionary<string, string?>
        {
            ["что произошло"] = incident.What,
            ["действия"] = incident.ActionsTaken,
            ["меры"] = incident.Measures,
            ["решение для пострадавших"] = incident.Remedy,
            ["контакт"] = incident.Contact,
        };

        List<AssistCheck> stop =
        [
            new(activeCampaigns.Count > 0
                ? $"Остановите рекламу: за последние 7 дней были расходы на {string.Join(", ", activeCampaigns)}"
                : "Остановите рекламу, если она запущена: расходов на рекламу за 7 дней в журнале нет", null),
            new(plannedPosts > 0
                ? $"Снимите или перенесите запланированные публикации: {plannedPosts} шт."
                : "Запланированных публикаций нет", plannedPosts == 0 ? true : null),
            new("Остановите продажу партии или услуги, если вред от неё", null),
        ];

        List<AssistCheck> protect =
        [
            new("Опубликуйте или разошлите предупреждение пострадавшим", null),
            new("Укажите контакт для обращений в карточке", !string.IsNullOrWhiteSpace(incident.Contact)),
        ];
        var warning = Fill(
            "Если вас это коснулось: [что произошло]. Пожалуйста, прекратите пользоваться товаром или услугой, сохраните чек, фото и переписку "
            + "и напишите нам: [контакт]. Если пострадало здоровье — обратитесь к врачу или позвоните 103.",
            facts);

        List<AssistCheck> questions =
        [
            new("Что произошло?", Has(incident.What)),
            new("Когда это случилось?", Has(incident.WhenText)),
            new("Где: филиал, канал, партия товара?", Has(incident.Where)),
            new("Кто пострадал и сколько людей?", Has(incident.WhoAffected)),
            new("Какие есть доказательства: фото, чеки, переписка, записи?", Has(incident.Evidence)),
        ];

        List<AssistCheck> fix =
        [
            new("Назовите причину: что именно сломалось или кто ошибся", Has(incident.Evidence)),
            new("Исправьте причину и запишите, что сделано", Has(incident.ActionsTaken)),
            new("Решите, что получат пострадавшие (компенсацию обещает только человек)", Has(incident.Remedy)),
            new("Опишите меры, чтобы не повторилось: проверка, обучение, смена поставщика", Has(incident.Measures)),
            new("Проверьте, что исправление работает, прежде чем объявлять", null),
        ];

        var report = Fill(
            "Что случилось: [что произошло]. Что мы сделали: [действия]. Для тех, кого это коснулось: [решение для пострадавших]. "
            + "Что изменили, чтобы не повторилось: [меры]. Вопросы — пишите: [контакт].",
            facts);

        var review = Review(incident, steps);
        return
        [
            new(1, stop, null),
            new(2, protect, warning),
            new(3, questions, null),
            new(7, fix, null),
            new(8, [new("Опубликуйте отчёт после исправления, текст утверждает человек", null)], report),
            new(10, review.Checks, review.Text),
        ];
    }

    /// <summary>Личный текст пострадавшему (шаг 6): только факты из карточки, без обещаний, которых нет в карточке.</summary>
    public static string PersonalText(Incident incident, string customerName)
    {
        ArgumentNullException.ThrowIfNull(incident);
        return Fill(
            $"Здравствуйте, {customerName}! Пишем по поводу ситуации: [что произошло]. Нам жаль, что это вас коснулось. "
            + "Что мы предлагаем: [решение для пострадавших]. Если остались вопросы, ответьте на это сообщение или напишите: [контакт].",
            new Dictionary<string, string?>
            {
                ["что произошло"] = incident.What,
                ["решение для пострадавших"] = incident.Remedy,
                ["контакт"] = incident.Contact,
            });
    }

    /// <summary>Похоже ли сообщение клиента на жалобу или негатив (шаги 6 и 9).</summary>
    public static bool IsComplaint(string? text) => text is not null && ComplaintWords().IsMatch(text);

    /// <summary>
    /// Счётчики репутации (шаг 9) по сообщениям окна: жалобы, недовольные клиенты и медиана времени ответа
    /// команды или агента на сообщение клиента.
    /// </summary>
    public static ReputationCounters Reputation(IReadOnlyList<ReputationMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var complaints = messages.Where(m => m.FromCustomer && IsComplaint(m.Text)).ToList();
        var replies = new List<double>();
        foreach (var conversation in messages.GroupBy(m => m.ConversationId))
        {
            DateTimeOffset? waiting = null;
            foreach (var m in conversation.OrderBy(m => m.SentAt))
            {
                if (m.FromCustomer)
                {
                    waiting ??= m.SentAt;
                }
                else if (waiting is { } since)
                {
                    replies.Add((m.SentAt - since).TotalMinutes);
                    waiting = null;
                }
            }
        }

        double? median = null;
        if (replies.Count > 0)
        {
            replies.Sort();
            var mid = replies.Count / 2;
            median = Math.Round(replies.Count % 2 == 1 ? replies[mid] : (replies[mid - 1] + replies[mid]) / 2, 1);
        }

        return new ReputationCounters(complaints.Count, complaints.Select(m => m.CustomerId).Distinct().Count(), median);
    }

    /// <summary>
    /// Запреты FR-1307 в тексте заявления: фальшивые отзывы и удаление честной критики.
    /// Возвращает найденную фразу или null.
    /// </summary>
    public static string? ForbiddenPhrase(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var match = Forbidden().Match(text);
        return match.Success ? match.Value : null;
    }

    private static (IReadOnlyList<AssistCheck> Checks, string Text) Review(Incident incident, IReadOnlyList<IncidentStep> steps)
    {
        var overdue = steps
            .Where(s => s.DueAt is { } due && (s.CompletedAt ?? DateTimeOffset.MaxValue) > due && s.Status == IncidentStepStatus.Done)
            .Select(s => s.Number)
            .ToList();
        var notDone = steps.Where(s => s.Status != IncidentStepStatus.Done && s.Number != 10).Select(s => s.Number).ToList();

        var lines = new List<string>
        {
            $"Инцидент «{incident.Title}».",
            $"Уровень: {LevelName(incident.Level)}, тип вины: {FaultName(incident.FaultType)}.",
            $"Шагов сделано: {steps.Count(s => s.Status == IncidentStepStatus.Done)} из {steps.Count}.",
        };
        if (overdue.Count > 0)
        {
            lines.Add($"С опозданием: шаги {string.Join(", ", overdue)}.");
        }

        var edits = new List<string>();
        if (overdue.Contains(3) || overdue.Contains(5))
        {
            edits.Add("Заранее назначить ответственного за факты и первое заявление, чтобы уложиться в 30 минут и 1 час");
        }

        if (string.IsNullOrWhiteSpace(incident.Contact))
        {
            edits.Add("Добавить в инструкцию постоянный контакт для пострадавших");
        }

        if (incident.DataBreach && incident.AuthorityNotifiedAt is { } notified && incident.AuthorityNotifyDueAt is { } due && notified > due)
        {
            edits.Add("Уведомление органа об утечке было позже срока — назначить ответственного за это заранее");
        }

        if (!string.IsNullOrWhiteSpace(incident.Measures))
        {
            edits.Add($"Внести в инструкцию меры: {incident.Measures.Trim()}");
        }

        if (edits.Count > 0)
        {
            lines.Add("Предлагаемые правки инструкции: " + string.Join("; ", edits) + ".");
        }

        List<AssistCheck> checks =
        [
            new("Все шаги 1–9 закрыты", notDone.Count == 0),
            new("Обсудите итог с командой и утвердите новую версию инструкции", null),
        ];
        return (checks, string.Join(' ', lines));
    }

    private static string Fill(string template, IReadOnlyDictionary<string, string?> facts) =>
        Placeholder().Replace(template, m => facts.GetValueOrDefault(m.Groups[1].Value) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : m.Value);

    private static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);

    private static string? First(Regex regex, string text)
    {
        var match = regex.Match(text);
        return match.Success ? match.Value.ToLowerInvariant() : null;
    }

    private static string LevelName(IncidentLevel? level) =>
        level is { } l ? CrisisRules.Levels.Single(d => d.Level == l).Title.ToLowerInvariant() : "не утверждён";

    private static string FaultName(FaultType? fault) =>
        fault is { } f ? CrisisRules.Strategies.Single(s => s.FaultType == f).Title.ToLowerInvariant() : "не определён";

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\b(?:отрав\w*|аллерги\w*|травм\w*|ожог\w*|вред\w* здоров\w*|госпитал\w*|больниц\w*|скорая|утечк\w*|слили|персональн\w* данн\w*|вирусн\w*|скандал\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RedWords();

    [GeneratedRegex(@"\b(?:спам\w*|провокац\w*|бот\w*|троллинг|оскорблен\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WatchWords();

    [GeneratedRegex(@"\b(?:жалоб\w*|брак\w*|сломал\w*|не приш\w*|не доставил\w*|опозд\w*|задерж\w*|возврат\w*|верните|обман\w*|грубо\w*|не работает|испорчен\w*|недовол\w*|шағым\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex YellowWords();

    [GeneratedRegex(@"\b(?:не подтверди\w*|фейк\w*|ложн\w*|слух\w*|неправда|подделан\w* скрин\w*|расталмады|жалған)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RumorWords();

    [GeneratedRegex(@"\b(?:мошенни\w*|взлом\w*|кража|украли|подделк\w*|поставщик\w*|авари\w* у партн\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VictimWords();

    [GeneratedRegex(@"\b(?:ошибк\w* сотрудник\w*|сотрудник\w* ошиб\w*|наруш\w*|наша ошибка|наша вина|виноват\w*|не проверил\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OurFaultWords();

    [GeneratedRegex(@"\b(?:снова|опять|повтор\w*|уже не первый|второй раз|третий раз)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RepeatWords();

    [GeneratedRegex(@"\b(?:сбой\w*|случайн\w*|впервые|единичн\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AccidentWords();

    [GeneratedRegex(@"\b(?:жалоб\w*|брак\w*|сломал\w*|не приш\w*|опозд\w*|верните|возврат\w*|обман\w*|ужас\w*|отврат\w*|кошмар\w*|разочарован\w*|недовол\w*|отравил\w*|больше не (закажу|приду|куплю)|шағым\w*|нашар)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComplaintWords();

    [GeneratedRegex(@"\b(?:(удал\w*|скро\w*|убер\w*|сотр\w*)\s+(\w+\s+){0,2}(отзыв\w*|комментари\w*|критик\w*|жалоб\w*)|(фейков\w*|фальшив\w*|накрут\w*|заказн\w*|купить|закажем)\s+(\w+\s+){0,1}отзыв\w*|пікір\w* өшір\w*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Forbidden();
}

/// <summary>Сообщение для счётчиков репутации: чьё, когда и текст.</summary>
public sealed record ReputationMessage(Guid ConversationId, Guid CustomerId, bool FromCustomer, DateTimeOffset SentAt, string? Text);
