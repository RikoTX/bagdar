using System.Text.Json;
using Bagdar.Api.Auth;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Inbox;

/// <summary>
/// Входящее сообщение в едином для всех каналов виде (CH-11.1). Каждый канал разбирает своё событие сам
/// и приводит его к этому виду, дальше путь один: клиент, диалог, сообщение, лид, агент.
/// </summary>
/// <param name="Account">Подключённый канал бизнеса, куда пришло сообщение.</param>
/// <param name="CustomerExternalId">Клиент в канале: wa_id в WhatsApp, id пользователя в Telegram.</param>
/// <param name="CustomerName">Имя из профиля мессенджера.</param>
/// <param name="CustomerPhone">Телефон клиента, если канал его знает: в WhatsApp всегда, в Telegram — если клиент поделился контактом.</param>
/// <param name="CustomerUsername">Ник в Telegram без @.</param>
/// <param name="ExternalMessageId">Идентификатор сообщения, уникальный среди всех каналов — защита от повторов (AC-16).</param>
/// <param name="SentAt">Время сообщения по данным канала.</param>
/// <param name="Text">Текст или подпись к медиа вида «[фото] подпись».</param>
public sealed record InboundMessage(
    ChannelAccount Account,
    string CustomerExternalId,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerUsername,
    string ExternalMessageId,
    DateTimeOffset SentAt,
    string Text);

/// <summary>
/// Сохранение входящего сообщения (FR-205, FR-301): клиент, диалог, сообщение и лид, затем событие во «Входящие»
/// и задача агенту. Каждое сообщение — в своей области DI с явно заданным бизнесом, поэтому глобальный фильтр
/// по business_id работает и без сессии.
/// </summary>
public sealed class InboundMessageStore(IServiceScopeFactory scopes, AgentRuntime.AgentWorkList agentQueue)
{
    private const int MaxTextLength = 4096;
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync(InboundMessage inbound, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        var account = inbound.Account;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BagdarDbContext>();

        // Повторное событие: сообщение уже сохранено (AC-16)
        if (await db.Messages.IgnoreQueryFilters().AnyAsync(m => m.ExternalId == inbound.ExternalMessageId, ct))
        {
            return;
        }

        scope.ServiceProvider.GetRequiredService<HttpBusinessContext>().UseBusiness(account.BusinessId);
        var notifier = scope.ServiceProvider.GetRequiredService<InboxNotifier>();

        var customer = await FindOrCreateCustomerAsync(db, inbound, ct);

        var conversation = await db.Conversations.SingleOrDefaultAsync(
            c => c.CustomerId == customer.Id && c.Channel == account.Channel, ct);
        if (conversation is null)
        {
            conversation = new Conversation
            {
                CustomerId = customer.Id,
                Channel = account.Channel,
                ChannelAccountId = account.Id,
                LastMessageAt = inbound.SentAt,
            };
            db.Conversations.Add(conversation);
        }

        conversation.ChannelAccountId = account.Id;
        if (conversation.LastCustomerMessageAt is null || inbound.SentAt > conversation.LastCustomerMessageAt)
        {
            conversation.LastCustomerMessageAt = inbound.SentAt;
        }

        if (inbound.SentAt > conversation.LastMessageAt)
        {
            conversation.LastMessageAt = inbound.SentAt;
        }

        conversation.UnreadCount++;
        conversation.AwaitingReply = true;

        db.Messages.Add(new Message
        {
            ConversationId = conversation.Id,
            Author = MessageAuthor.Customer,
            Text = inbound.Text.Length > MaxTextLength ? inbound.Text[..MaxTextLength] : inbound.Text,
            ExternalId = inbound.ExternalMessageId,
            DeliveryStatus = DeliveryStatus.Received,
            SentAt = inbound.SentAt,
        });

        // Лид создаётся при первом сообщении клиента (FR-301)
        var lead = await db.Leads.Where(l => l.ConversationId == conversation.Id).OrderByDescending(l => l.CreatedAt).FirstOrDefaultAsync(ct);
        var leadChanged = false;
        if (lead is null)
        {
            lead = new Lead { CustomerId = customer.Id, ConversationId = conversation.Id, Stage = LeadStage.New };
            db.Leads.Add(lead);
            leadChanged = true;
        }

        // Источник лида по кодовому слову или ссылке из публикации (FR-302), пока он неизвестен и человек его не задал
        if (lead.PostId is null && !lead.SourceSetManually && await DetectSourceAsync(db, inbound.Text, ct) is { } post)
        {
            lead.PostId = post.Id;
            lead.PromoCode = post.CodeWord;
            leadChanged = true;
            db.AuditLog.Add(new AuditLogEntry
            {
                ActorType = AuditActorType.System,
                Action = "lead.source_detected",
                ObjectType = "lead",
                ObjectId = lead.Id,
                AfterJson = JsonSerializer.Serialize(new { postId = post.Id, codeWord = post.CodeWord }, AuditJson),
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // То же событие обработано параллельно — второе сохранение не нужно. Иначе ошибка настоящая.
            await using var check = scopes.CreateAsyncScope();
            var fresh = check.ServiceProvider.GetRequiredService<BagdarDbContext>();
            if (await fresh.Messages.IgnoreQueryFilters().AnyAsync(m => m.ExternalId == inbound.ExternalMessageId, ct))
            {
                return;
            }

            throw;
        }

        await notifier.MessageCreatedAsync(account.BusinessId, conversation.Id, ct);

        // Агент отвечает в фоне: фильтр темы, ответ по базе, статус лида, передача человеку (FR-205)
        agentQueue.Enqueue(new AgentRuntime.AgentJob(account.BusinessId, conversation.Id));
        if (leadChanged)
        {
            await notifier.LeadUpdatedAsync(account.BusinessId, lead.Id, ct);
        }
    }

    private static async Task<SourcePost?> DetectSourceAsync(BagdarDbContext db, string text, CancellationToken ct)
    {
        var posts = await db.Posts.AsNoTracking()
            .OrderByDescending(p => p.PublishOn)
            .Select(p => new SourcePost(p.Id, p.CodeWord, p.Link))
            .ToListAsync(ct);
        return LeadSource.Detect(text, posts);
    }

    private static async Task<Customer> FindOrCreateCustomerAsync(BagdarDbContext db, InboundMessage inbound, CancellationToken ct)
    {
        var id = inbound.CustomerExternalId;
        var channel = inbound.Account.Channel;
        var customer = channel switch
        {
            Channel.WhatsApp => await db.Customers.SingleOrDefaultAsync(c => c.WhatsAppId == id, ct),
            Channel.Telegram => await db.Customers.SingleOrDefaultAsync(c => c.TelegramId == id, ct),
            _ => throw new NotSupportedException($"Входящие из канала {channel} ещё не принимаются"),
        };

        if (customer is null)
        {
            customer = new Customer();
            db.Customers.Add(customer);
            if (channel == Channel.WhatsApp)
            {
                customer.WhatsAppId = id;
            }
            else
            {
                customer.TelegramId = id;
            }
        }

        // Имя, ник и телефон из мессенджера обновляются, если клиент их сменил или впервые прислал
        if (inbound.CustomerName is { Length: > 0 } name && customer.Name != name)
        {
            customer.Name = name.Length > 200 ? name[..200] : name;
        }

        if (inbound.CustomerUsername is { Length: > 0 } username)
        {
            customer.TelegramUsername = username;
            customer.Name ??= "@" + username;
        }

        if (inbound.CustomerPhone is { Length: > 0 } phone)
        {
            customer.Phone = phone;
        }

        return customer;
    }
}
