using System.Globalization;
using System.Text.Json;
using Bagdar.Agent.CustomerReply;
using Bagdar.Agent.Llm;
using Bagdar.Agent.Privacy;
using Bagdar.Api.Auth;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Profile;
using Bagdar.Domain.Agent;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Content;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Crisis;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Threading = System.Threading.Channels;

namespace Bagdar.Api.AgentRuntime;

/// <summary>Диалог, в котором агенту нужно ответить на сообщение клиента.</summary>
public sealed record AgentJob(Guid BusinessId, Guid ConversationId);

/// <summary>Очередь работы агента. Вызов модели идёт в фоне, чтобы вебхук отвечал Meta сразу (PERF-01).</summary>
public sealed class AgentWorkList
{
    private readonly Threading.Channel<AgentJob> _channel = Threading.Channel.CreateUnbounded<AgentJob>();

    public void Enqueue(AgentJob job) => _channel.Writer.TryWrite(job);

    public IAsyncEnumerable<AgentJob> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Фоновый обработчик очереди агента: по одному диалогу за раз.</summary>
public sealed partial class AgentProcessor(AgentWorkList queue, IServiceScopeFactory scopes, ILogger<AgentProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<HttpBusinessContext>().UseBusiness(job.BusinessId);
                await scope.ServiceProvider.GetRequiredService<CustomerReplyService>().HandleAsync(job.ConversationId, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(logger, job.ConversationId, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Agent failed for conversation {ConversationId}")]
    private static partial void LogFailed(ILogger logger, Guid conversationId, Exception exception);
}

/// <summary>
/// Ответ агента клиенту (раздел 7.1): обезличивание → контекст из базы → модель (JSON) → проверка на сервере →
/// один повтор → действие по этапу самостоятельности (5.2) → журнал ai_calls и audit_log.
/// Нет ключа модели — агент молчит, отвечают люди. Модель недоступна — диалог передаётся человеку (PERF-06).
/// </summary>
public sealed class CustomerReplyService(
    BagdarDbContext db,
    ILlmClient llm,
    IEnumerable<IMessagingChannel> channels,
    InboxNotifier notifier,
    TimeProvider timeProvider,
    IOptions<RegionOptions> region,
    Playbooks.LimitsService limits)
{
    private const int HistoryLimit = 20;
    private static readonly TimeSpan StillWaitingEvery = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public async Task HandleAsync(Guid conversationId, CancellationToken ct)
    {
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId, ct);
        var history = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.SentAt).ThenByDescending(m => m.CreatedAt)
            .Take(HistoryLimit)
            .ToListAsync(ct);
        history.Reverse();

        // Отвечать нужно, только если последнее слово за клиентом
        if (conversation is null || history.Count == 0 || history[^1].Author != MessageAuthor.Customer)
        {
            return;
        }

        // Владелец выключил агента: ни черновиков, ни ответов — клиентам отвечают люди
        var business = await db.Businesses.SingleAsync(ct);
        if (business.AgentOff)
        {
            return;
        }

        var customer = await db.Customers.SingleAsync(c => c.Id == conversation.CustomerId, ct);

        // Согласие работает и без модели; ответ «согласен / не согласен» агенту дальше не передаётся
        if (await HandleConsentAsync(conversation, customer, business, history[^1].Text, ct) || !llm.IsConfigured)
        {
            return;
        }

        var lead = await db.Leads.Where(l => l.ConversationId == conversation.Id).OrderByDescending(l => l.CreatedAt).FirstOrDefaultAsync(ct);

        // Клиент передумал звать менеджера («менеджер не нужен») — снова отвечает агент
        if (conversation.NeedsHuman && conversation.HandoffKind == HandoffKind.AskedHuman
            && CustomerReplyAgent.DeclinesManager(history[^1].Text))
        {
            conversation.NeedsHuman = false;
            conversation.HandoffKind = null;
            conversation.HandoffReason = null;
            conversation.HandedOffAt = null;
        }

        // Диалог уже ждёт человека — клиенту уже сказали, что зовём менеджера, повторять не нужно
        var alreadyWaiting = conversation.NeedsHuman;
        var firstAiMessage = !await db.Messages.AnyAsync(m => m.ConversationId == conversation.Id && m.Author == MessageAuthor.Ai, ct);
        var holds = !alreadyWaiting && ReplyRouting.SendsHolding(business.AutonomyStage, conversation.AgentPaused);

        // Клиент написал «менеджер» — зовём человека сразу, без модели (CH-11.9, AI-7.8.2)
        if (CustomerReplyAgent.AsksForManager(history[^1].Text))
        {
            conversation.Situation = null;
            conversation.SituationProductId = null;
            var newly = HandOff(conversation, lead, HandoffKind.AskedHuman, "Клиент просит менеджера");
            var held = await SendHoldingAsync(conversation, customer, business, history, holds, alreadyWaiting, customer.Language, firstAiMessage, ct);
            await db.SaveChangesAsync(ct);
            await NotifyAsync(conversation, lead, held, newly, ct);
            return;
        }

        // Лимит расходов на месяц исчерпан — агент сам не отвечает, диалог идёт людям, владелец уведомлён (NFR-12)
        var limit = await limits.CheckAsync(business, conversation.Channel, ct);
        if (limit.Reached)
        {
            var newly = HandOff(conversation, lead, HandoffKind.AgentFailed, $"{limit.Reason} — ответьте вручную");

            // В платном канале не тратим сообщение даже на «зову менеджера»
            var held = conversation.Channel != Channel.WhatsApp && await SendHoldingAsync(conversation, customer, business, history, holds, alreadyWaiting, customer.Language, firstAiMessage, ct);
            await db.SaveChangesAsync(ct);
            await NotifyAsync(conversation, lead, held, newly, ct);
            return;
        }

        var (context, anonymizer, productIds) = await BuildContextAsync(business, customer, history, ct);
        var check = await AskModelAsync(context, conversation.Id, ct);

        if (check is null || !check.Passed)
        {
            // Модель недоступна или дважды ответила с нарушениями — клиент не должен остаться без ответа: зовём человека
            var newly = HandOff(
                conversation,
                lead,
                HandoffKind.AgentFailed,
                check is null ? "Агент недоступен — ответьте вручную" : "Агент не смог ответить по данным бизнеса — ответьте вручную");
            var held = await SendHoldingAsync(conversation, customer, business, history, holds, alreadyWaiting, customer.Language, firstAiMessage, ct);
            await db.SaveChangesAsync(ct);
            await NotifyAsync(conversation, lead, held, newly, ct);
            return;
        }

        var reply = check.Reply!;
        customer.Language = reply.Language;
        ApplyLead(lead, reply);

        // Ситуация и товар для подсказки продавцу (FR-404, FR-406)
        conversation.Situation = reply.Situation;
        conversation.SituationProductId = reply.Sources
            .Select(s => productIds.TryGetValue(s, out var id) ? id : (Guid?)null)
            .FirstOrDefault(id => id is not null);

        // Передача продавцу (FR-401): нет данных, нужен человек или горячий лид
        var hot = reply.LeadStatus == "hot";
        var handedOff = false;
        if (reply.Handoff)
        {
            handedOff = HandOff(conversation, lead, reply.HandoffKind ?? HandoffKind.Other, reply.HandoffReason ?? "Нужен человек");
        }
        else if (hot)
        {
            handedOff = HandOff(conversation, lead, HandoffKind.HotLead, $"Горячий лид: {reply.LeadReason ?? reply.LeadNeed ?? "готов купить"}");
        }
        else
        {
            conversation.NeedsHuman = false;
            conversation.HandoffReason = null;
            conversation.HandoffKind = null;
            conversation.HandedOffAt = null;
        }

        // Жалоба в диалоге — агент предлагает инцидент в кризисный центр, открывает его человек (FR-1301)
        var proposedIncident = reply.Handoff && reply.HandoffKind is HandoffKind.Complaint or HandoffKind.Health
            ? await ProposeIncidentAsync(conversation, customer, reply.HandoffKind.Value, reply.HandoffReason, ct)
            : null;

        var text = anonymizer.Unmask(reply.ReplyText);
        if (text.Length > 0 && firstAiMessage)
        {
            text = CustomerReplyAgent.Disclosure(reply.Language, business.Name) + "\n\n" + text;
        }

        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.Agent,
            Action = "agent.reply_proposed",
            ObjectType = "conversation",
            ObjectId = conversation.Id,
            AiProposalJson = JsonSerializer.Serialize(new { reply.Scope, reply.LeadStatus, reply.LeadReason, reply.Handoff, reply.HandoffReason, reply.Sources, reply.MissingData }, Json),
        });

        if (reply.Handoff
            && await SendHoldingAsync(conversation, customer, business, history, holds, alreadyWaiting, reply.Language, firstAiMessage, ct))
        {
            // Клиенту сказали, что зовём менеджера; ответ по существу пишет человек, черновик агента не нужен
            await db.SaveChangesAsync(ct);
            await notifier.MessageCreatedAsync(conversation.BusinessId, conversation.Id, ct);
        }
        else if (text.Length > 0)
        {
            var route = ReplyRouting.Decide(business.AutonomyStage, conversation.AgentPaused, reply);
            if (route.AutoSend && await TrySendAsync(conversation, customer, text, ct))
            {
                await db.SaveChangesAsync(ct);
                await notifier.MessageCreatedAsync(conversation.BusinessId, conversation.Id, ct);
            }
            else
            {
                await ProposeAsync(conversation.Id, text, route.Reason, ct);
                await db.SaveChangesAsync(ct);
            }
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        await NotifyAsync(conversation, lead, messageCreated: false, handedOff, ct);
        if (proposedIncident is { } incidentId)
        {
            await notifier.IncidentUpdatedAsync(conversation.BusinessId, incidentId, ct);
        }
    }

    /// <summary>
    /// Согласие клиента (NFR-02, FR-306). Первое сообщение — отправить запрос с кнопками (текст фиксированный, поэтому
    /// уходит на любом этапе) и дальше отвечать как обычно. Ответ на запрос — записать и подтвердить.
    /// Возвращает true, если сообщение клиента было ответом на запрос.
    /// </summary>
    private async Task<bool> HandleConsentAsync(
        Conversation conversation, Customer customer, Domain.Businesses.Business business, string text, CancellationToken ct)
    {
        if (customer.ConsentRequestedAt is null)
        {
            // Уведомление не отвечает на вопрос клиента: диалог остаётся в «ждут ответа»
            var awaiting = conversation.AwaitingReply;

            // Кнопки есть только у Telegram; другие каналы пока не спрашиваем
            if (conversation.Channel == Channel.Telegram
                && await TrySendAsync(conversation, customer, ConsentTexts.Request(business.Name), ct, ConsentTexts.Buttons))
            {
                customer.ConsentRequestedAt = timeProvider.GetUtcNow();
                conversation.AwaitingReply = awaiting;
                await db.SaveChangesAsync(ct);
                await notifier.MessageCreatedAsync(conversation.BusinessId, conversation.Id, ct);
            }

            return false;
        }

        if (ConsentTexts.Parse(text) is not { } given)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var type in Enum.GetValues<ConsentType>())
        {
            db.Consents.Add(new Consent { CustomerId = customer.Id, Type = type, Given = given, DecidedAt = now, Source = conversation.Channel });
        }

        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.System,
            Action = given ? "consent.given" : "consent.refused",
            ObjectType = "conversation",
            ObjectId = conversation.Id,
            AfterJson = JsonSerializer.Serialize(new { customerId = customer.Id, given }, Json),
        });

        var kazakh = ConsentTexts.IsKazakh(text);
        await TrySendAsync(conversation, customer, given ? ConsentTexts.Accepted(kazakh) : ConsentTexts.Refused(kazakh), ct);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(conversation, lead: null, messageCreated: true, handedOff: false, ct);
        return true;
    }

    /// <summary>
    /// Предложить инцидент по жалобе (FR-1301, FR-1302): статус «предложен», уровень по таблице FR-1304 с объяснением.
    /// Факты агент не заполняет — их вносит человек (FR-1307). Один открытый или предложенный инцидент на диалог.
    /// </summary>
    private async Task<Guid?> ProposeIncidentAsync(Conversation conversation, Customer customer, HandoffKind kind, string? reason, CancellationToken ct)
    {
        var exists = await db.Incidents.AnyAsync(
            i => i.ConversationId == conversation.Id && (i.Status == IncidentStatus.Proposed || i.Status == IncidentStatus.Open), ct);
        if (exists)
        {
            return null;
        }

        var health = kind == HandoffKind.Health;
        var who = customer.Name ?? customer.Phone ?? customer.TelegramUsername;
        var title = (health ? "Вред здоровью" : "Жалоба клиента") + (who is null ? string.Empty : $": {who}");
        var why = health
            ? "Клиент пишет о вреде здоровью — по таблице уровней это красный"
            : "Жалоба на товар или сервис — по таблице уровней это жёлтый";
        if (!string.IsNullOrWhiteSpace(reason))
        {
            why += $". Агент: {reason.Trim()}";
        }

        var incident = new Incident
        {
            Title = title.Length > 200 ? title[..200] : title,
            Status = IncidentStatus.Proposed,
            SuggestedLevel = health ? IncidentLevel.Red : IncidentLevel.Yellow,
            SuggestedLevelReason = why.Length > 500 ? why[..500] : why,
            ConversationId = conversation.Id,
            ProposedByAgent = true,
        };
        db.Incidents.Add(incident);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.Agent,
            Action = "incident.proposed",
            ObjectType = "incident",
            ObjectId = incident.Id,
            AiProposalJson = JsonSerializer.Serialize(new { conversationId = conversation.Id, kind, incident.SuggestedLevel, reason }, Json),
        });

        // Сохраняется вместе с ответом агента ниже
        return incident.Id;
    }

    /// <summary>
    /// Передать диалог человеку (FR-401): причина, время передачи, этап лида «Передан продавцу».
    /// Возвращает true, если диалог только что перешёл к человеку — тогда продавцу уходит уведомление (FR-402).
    /// </summary>
    private bool HandOff(Conversation conversation, Lead? lead, HandoffKind kind, string reason)
    {
        var newly = !conversation.NeedsHuman;
        conversation.NeedsHuman = true;
        conversation.HandoffKind = kind;
        conversation.HandoffReason = reason.Length > 500 ? reason[..500] : reason;
        if (newly || conversation.HandedOffAt is null)
        {
            conversation.HandedOffAt = timeProvider.GetUtcNow();
        }

        if (lead is { Stage: LeadStage.New or LeadStage.InDialog })
        {
            lead.Stage = LeadStage.HandedOff;
        }

        if (newly)
        {
            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.Agent,
                Action = "conversation.handed_off",
                ObjectType = "conversation",
                ObjectId = conversation.Id,
                AfterJson = JsonSerializer.Serialize(new { kind, reason = conversation.HandoffReason }, Json),
            });
        }

        return newly;
    }

    private async Task NotifyAsync(Conversation conversation, Lead? lead, bool messageCreated, bool handedOff, CancellationToken ct)
    {
        if (messageCreated)
        {
            await notifier.MessageCreatedAsync(conversation.BusinessId, conversation.Id, ct);
        }

        await notifier.ConversationUpdatedAsync(conversation.BusinessId, conversation.Id, ct);
        if (handedOff)
        {
            await notifier.HandedOffAsync(conversation.BusinessId, conversation.Id, ct);
        }

        if (lead is not null)
        {
            await notifier.LeadUpdatedAsync(conversation.BusinessId, lead.Id, ct);
        }
    }

    private async Task<ReplyCheck?> AskModelAsync(ReplyContext context, Guid conversationId, CancellationToken ct)
    {
        var messages = CustomerReplyAgent.Messages(context);
        ReplyCheck? check = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            LlmResponse response;
            try
            {
                response = await llm.CompleteJsonAsync(messages, ct);
            }
            catch (LlmException e)
            {
                LogCall(conversationId, attempt, null, false, e.Message);
                await db.SaveChangesAsync(ct);
                return null;
            }

            check = CustomerReplyAgent.Check(response.Content, context);
            LogCall(conversationId, attempt, response, check.Passed, check.Errors.Count > 0 ? string.Join("; ", check.Errors) : null);
            if (check.Passed)
            {
                return check;
            }

            messages = CustomerReplyAgent.RetryMessages(context, response.Content, check.Errors);
        }

        return check;
    }

    /// <summary>
    /// Сказать клиенту, что вопрос у менеджера. Первый раз — при передаче; если клиент пишет снова, а человек ещё не ответил, —
    /// короткое напоминание не чаще раза в 10 минут, чтобы клиент не остался в тишине. Этап 1 и пауза — агент сам не пишет.
    /// </summary>
    private async Task<bool> SendHoldingAsync(
        Conversation conversation, Customer customer, Domain.Businesses.Business business, List<Message> history,
        bool holds, bool alreadyWaiting, string? language, bool firstAiMessage, CancellationToken ct)
    {
        if (holds)
        {
            return await TrySendAsync(conversation, customer, CustomerReplyAgent.HoldingReply(language, business.Name, firstAiMessage), ct);
        }

        if (!alreadyWaiting || !ReplyRouting.SendsHolding(business.AutonomyStage, conversation.AgentPaused))
        {
            return false;
        }

        var lastOutgoing = history.LastOrDefault(m => m.Author != MessageAuthor.Customer);
        var humanAnswered = conversation.HandedOffAt is { } since && history.Any(m => m.Author == MessageAuthor.Human && m.SentAt >= since);
        if (humanAnswered || (lastOutgoing is not null && timeProvider.GetUtcNow() - lastOutgoing.SentAt < StillWaitingEvery))
        {
            return false;
        }

        return await TrySendAsync(conversation, customer, CustomerReplyAgent.StillWaitingReply(language), ct);
    }

    private async Task<(ReplyContext Context, Anonymizer Anonymizer, Dictionary<string, Guid> ProductIds)> BuildContextAsync(
        Domain.Businesses.Business business, Customer customer, List<Message> history, CancellationToken ct)
    {
        var facts = new List<Fact> { new("business.name", business.Name) };
        void Add(string id, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                facts.Add(new Fact(id, value));
            }
        }

        Add("business.niche", business.Niche);
        Add("business.city", business.City);
        Add("business.schedule", ScheduleText(business.ScheduleJson));
        Add("business.delivery", business.Delivery);
        Add("business.payment", business.Payment);
        Add("business.instagram", business.InstagramUsername is { } ig ? "@" + ig : null);
        Add("business.telegram", business.TelegramUsername is { } tg ? "@" + tg : null);

        // Короткие номера вместо GUID: модель ссылается на них без ошибок, сервер переводит обратно
        var products = await db.Products.AsNoTracking().Where(p => p.Active).OrderBy(p => p.Name).ThenBy(p => p.Variant).Take(300).ToListAsync(ct);
        var productIds = products.Select((p, i) => (Key: $"product:{i + 1}", p.Id)).ToDictionary(x => x.Key, x => x.Id, StringComparer.Ordinal);
        facts.AddRange(products.Select((p, i) => new Fact(
            $"product:{i + 1}",
            $"{p.Name}{(p.Variant is { } v ? $", {v}" : string.Empty)} — {p.Price.ToString("#,0", Ru)} ₸, {(p.InStock ? "в наличии" : "нет в наличии")}{(p.Description is { } d ? $". {d}" : string.Empty)}")));

        var faq = await db.FaqItems.AsNoTracking().OrderBy(f => f.CreatedAt).Take(100).ToListAsync(ct);
        facts.AddRange(faq.Select((f, i) => new Fact($"faq:{i + 1}", $"Вопрос: {f.Question} Ответ: {f.Answer}")));

        var today = Today();
        var promotions = (await db.Promotions.AsNoTracking().ToListAsync(ct))
            .Where(p => KnowledgeService.StatusOn(p.StartsOn, p.EndsOn, today) == Contracts.PromotionStatus.Active)
            .ToList();
        facts.AddRange(promotions.Select((p, i) => new Fact(
            $"promotion:{i + 1}",
            $"Акция «{p.Title}»: {p.Terms}{(p.EndsOn is { } end ? $" (до {end.ToString("dd.MM.yyyy", Ru)})" : string.Empty)}")));

        // Оффер из утверждённой публикации контент-плана: клиент пишет кодовое слово из поста — агент знает, что ему обещали
        var since = today.AddDays(-45);
        var posts = await db.Posts.AsNoTracking()
            .Where(p => (p.Status == PostStatus.Approved || p.Status == PostStatus.Published) && p.Offer != null && p.PublishOn >= since)
            .OrderByDescending(p => p.PublishOn)
            .Take(20)
            .ToListAsync(ct);
        facts.AddRange(posts.Select((p, i) => new Fact(
            $"promotion:{promotions.Count + i + 1}",
            $"Акция из публикации «{p.Topic}», кодовое слово {p.CodeWord} (клиент пишет его в чат): {p.Offer}"
            + (p.FinalText is { Length: > 0 } text ? $". Текст публикации: {(text.Length > 1500 ? text[..1500] : text)}" : string.Empty))));

        // Имя клиента — целиком и по частям: обезличиваем до отправки в модель (AI-7.1.1)
        var anonymizer = new Anonymizer();
        var names = customer.Name is { } name ? name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Prepend(name).ToList() : [];
        var items = history.Select(m => new HistoryItem(m.Author == MessageAuthor.Customer, anonymizer.Mask(m.Text, names))).ToList();

        var context = new ReplyContext(
            business.Name,
            business.Tone?.ToString(),
            business.Languages,
            facts,
            promotions.Count + posts.Count > 0,
            items)
        {
            PersonalDataAllowed = await db.Consents.AsNoTracking()
                .Where(c => c.CustomerId == customer.Id && c.Type == ConsentType.Messaging)
                .OrderByDescending(c => c.DecidedAt)
                .Select(c => (bool?)c.Given)
                .FirstOrDefaultAsync(ct) == true,
        };
        return (context, anonymizer, productIds);
    }

    private static void ApplyLead(Lead? lead, AgentReply reply)
    {
        if (lead is null)
        {
            return;
        }

        if (reply.LeadStatus is { } status)
        {
            lead.Temperature = status switch
            {
                "hot" => LeadTemperature.Hot,
                "warm" => LeadTemperature.Warm,
                _ => LeadTemperature.Cold,
            };
            lead.TemperatureReason = reply.LeadReason;
        }

        if (reply.LeadNeed is { } need)
        {
            lead.Need = need.Length > 1000 ? need[..1000] : need;
        }
    }

    private async Task<bool> TrySendAsync(
        Conversation conversation, Customer customer, string text, CancellationToken ct, IReadOnlyList<string>? choices = null)
    {
        var now = timeProvider.GetUtcNow();
        var channel = channels.SingleOrDefault(c => c.Channel == conversation.Channel);
        var account = await db.ChannelAccounts.SingleOrDefaultAsync(a => a.Id == conversation.ChannelAccountId, ct);
        if (!ReplyWindow.CanSendText(conversation.Channel, conversation.LastCustomerMessageAt, now)
            || channel is not { IsConfigured: true }
            || account is null
            || ReplyWindow.RecipientId(conversation.Channel, customer) is not { } recipientId)
        {
            return false;
        }

        var sent = choices is null
            ? await channel.SendTextAsync(account, recipientId, text, ct)
            : await channel.SendChoicesAsync(account, recipientId, text, choices, ct);
        if (!sent.Succeeded)
        {
            return false;
        }

        db.Messages.Add(new Message
        {
            ConversationId = conversation.Id,
            Author = MessageAuthor.Ai,
            Text = text,
            ExternalId = sent.ExternalId,
            DeliveryStatus = DeliveryStatus.Sent,
            SentAt = now,
        });
        conversation.LastMessageAt = now;
        conversation.AwaitingReply = false;
        return true;
    }

    /// <summary>Черновик на подтверждение. Неутверждённый черновик в диалоге один — новый ответ его заменяет.</summary>
    private async Task ProposeAsync(Guid conversationId, string text, string reason, CancellationToken ct)
    {
        var pending = await db.ActionRequests.SingleOrDefaultAsync(
            a => a.ConversationId == conversationId && a.Status == ActionStatus.Proposed && a.Type == ActionType.SendMessage, ct);
        if (pending is null)
        {
            db.ActionRequests.Add(new ActionRequest
            {
                Type = ActionType.SendMessage,
                Status = ActionStatus.Proposed,
                ConversationId = conversationId,
                DraftText = text,
                Reason = reason,
            });
        }
        else
        {
            pending.DraftText = text;
            pending.Reason = reason;
        }
    }

    private void LogCall(Guid conversationId, int attempt, LlmResponse? response, bool passed, string? errors) =>
        db.AiCalls.Add(new AiCall
        {
            Context = "customer_reply",
            ConversationId = conversationId,
            Model = response?.Model ?? llm.Model ?? "unknown",
            Attempt = attempt,
            InputTokens = response?.InputTokens ?? 0,
            OutputTokens = response?.OutputTokens ?? 0,
            LatencyMs = (int)(response?.Latency.TotalMilliseconds ?? 0),
            Passed = passed,
            Errors = errors is { Length: > 2000 } ? errors[..2000] : errors,
        });

    private static string? ScheduleText(string? json)
    {
        var schedule = BusinessSchedule.Deserialize(json);
        if (schedule is null)
        {
            return null;
        }

        var names = new Dictionary<string, string>
        {
            ["mon"] = "пн", ["tue"] = "вт", ["wed"] = "ср", ["thu"] = "чт", ["fri"] = "пт", ["sat"] = "сб", ["sun"] = "вс",
        };
        return "График работы: " + string.Join(", ", schedule.Select(d => d.Closed ? $"{names[d.Day]} выходной" : $"{names[d.Day]} {d.Opens}–{d.Closes}"));
    }

    private DateOnly Today()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
    }
}

/// <summary>Решение: отправить ответ агента сразу или положить черновик на подтверждение.</summary>
public sealed record ReplyRoute(bool AutoSend, string Reason);

/// <summary>
/// Таблица 5.2: что требует подтверждения на каждом этапе самостоятельности.
/// 1 «Помощник» — всё через человека; 2 «Полуавтомат» — сам отвечает только про цены, наличие и график;
/// 3 «Автомат» — отвечает сам, кроме передачи человеку. Пауза агента в диалоге — всегда только черновик.
/// </summary>
public static class ReplyRouting
{
    public static ReplyRoute Decide(int autonomyStage, bool agentPaused, AgentReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (agentPaused)
        {
            return new ReplyRoute(false, "Агент на паузе в этом диалоге");
        }

        if (reply.Handoff)
        {
            return new ReplyRoute(false, "Вопрос передан человеку");
        }

        return autonomyStage switch
        {
            >= 3 => new ReplyRoute(true, "Этап «Автомат»"),
            2 when reply.Scope == ReplyScope.InScope && reply.IsInfoTopic => new ReplyRoute(true, "Этап «Полуавтомат»: цены, наличие, график"),
            2 => new ReplyRoute(false, "Этап «Полуавтомат»: такие ответы утверждает человек"),
            _ => new ReplyRoute(false, "Этап «Помощник»: каждый ответ утверждает человек"),
        };
    }

    /// <summary>
    /// Сообщать ли клиенту сразу, что вопрос передан менеджеру. Текст фиксированный, без фактов, поэтому на этапах 2 и 3
    /// уходит без подтверждения. На этапе 1 и на паузе агент сам клиенту не пишет.
    /// </summary>
    public static bool SendsHolding(int autonomyStage, bool agentPaused) => !agentPaused && autonomyStage >= 2;
}
