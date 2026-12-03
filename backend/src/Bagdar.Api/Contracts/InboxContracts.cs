using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using FluentValidation;

namespace Bagdar.Api.Contracts;

/// <summary>Клиент: имя из мессенджера (может не быть) и телефон.</summary>
public sealed record CustomerResponse(Guid Id, string? Name, string? Phone);

public sealed record LastMessageResponse(string Text, MessageAuthor Author, DateTimeOffset SentAt);

public sealed record LeadSummaryResponse(Guid Id, LeadStage Stage, LeadTemperature? Temperature);

/// <summary>
/// Диалог во «Входящих» (FR-201). WindowExpiresAt — до какого момента можно ответить свободным текстом
/// (24 часа после последнего сообщения клиента, FR-206). Null — клиент ещё не писал.
/// </summary>
public sealed record ConversationResponse(
    Guid Id,
    Channel Channel,
    CustomerResponse Customer,
    LastMessageResponse? LastMessage,
    int Unread,
    bool AwaitingReply,
    bool AgentPaused,
    Guid? AssignedUserId,
    string? AssignedUserName,
    LeadSummaryResponse? Lead,
    DateTimeOffset? WindowExpiresAt,
    DateTimeOffset LastMessageAt,
    bool NeedsHuman,
    string? HandoffReason,
    bool HasDraft);

/// <summary>Действие на подтверждение (5.2): пока — черновик ответа агента клиенту.</summary>
public sealed record ActionResponse(
    Guid Id,
    Bagdar.Domain.Agent.ActionType Type,
    Bagdar.Domain.Agent.ActionStatus Status,
    Guid? ConversationId,
    string DraftText,
    string? FinalText,
    string? Reason,
    DateTimeOffset CreatedAt);

/// <summary>Утвердить черновик. Text — правленый текст; пусто — уходит черновик как есть.</summary>
public sealed record ApproveActionRequest(string? Text);

public sealed class ApproveActionRequestValidator : AbstractValidator<ApproveActionRequest>
{
    public ApproveActionRequestValidator()
    {
        RuleFor(r => r.Text).MaximumLength(4096).WithName("Текст");
    }
}

/// <summary>Сообщение в ленте (FR-202, FR-203): автор, время, статус доставки.</summary>
public sealed record MessageResponse(
    Guid Id,
    MessageAuthor Author,
    string? AuthorName,
    string Text,
    DeliveryStatus DeliveryStatus,
    string? DeliveryError,
    DateTimeOffset SentAt);

public sealed record ConversationMessagesResponse(ConversationResponse Conversation, IReadOnlyList<MessageResponse> Messages);

/// <summary>Ручной ответ человека клиенту (FR-204, FR-403).</summary>
public sealed record ReplyRequest(string Text);

/// <summary>Назначить продавца. UserId = null — снять назначение.</summary>
public sealed record AssignConversationRequest(Guid? UserId);

public sealed class ReplyRequestValidator : AbstractValidator<ReplyRequest>
{
    public ReplyRequestValidator()
    {
        RuleFor(r => r.Text).NotEmpty().MaximumLength(4096).WithName("Текст");
    }
}

/// <summary>Лид в мини-CRM (FR-306). Amount — сумма отмеченных оплат в тенге.</summary>
public sealed record LeadResponse(
    Guid Id,
    CustomerResponse Customer,
    Guid ConversationId,
    Channel Channel,
    string? PromoCode,
    Guid? PostId,
    string? PostTopic,
    bool SourceSetManually,
    string? Need,
    LeadTemperature? Temperature,
    string? TemperatureReason,
    LeadStage Stage,
    long Amount,
    Guid? SellerUserId,
    string? SellerName,
    string? NextStep,
    string? RefusalReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool? MessagingConsent,
    DateTimeOffset? MessagingConsentAt);

/// <summary>
/// Правка лида человеком. Передаются все изменяемые поля: null — поле пустое.
/// Этап «Оплачено» ставится только отметкой оплаты с суммой (POST /leads/{id}/sales), отказ — только с причиной.
/// </summary>
public sealed record UpdateLeadRequest(
    LeadStage Stage,
    LeadTemperature? Temperature,
    string? Need,
    string? NextStep,
    string? RefusalReason,
    Guid? SellerUserId);

/// <summary>Публикация, которую можно выбрать источником лида (FR-302). TelegramLink — ссылка на бота для текста публикации.</summary>
public sealed record LeadSourceOption(Guid PostId, string CodeWord, string Topic, DateOnly PublishOn, string? TelegramLink);

/// <summary>Источник лида, выбранный человеком. PostId = null — «неизвестен».</summary>
public sealed record SetLeadSourceRequest(Guid? PostId);

/// <summary>Отметка оплаты или записи (FR-305): сумма обязательна. Без даты — сегодня по времени региона.</summary>
public sealed record MarkSaleRequest(long Amount, DateOnly? SoldOn);

public sealed class UpdateLeadRequestValidator : AbstractValidator<UpdateLeadRequest>
{
    public UpdateLeadRequestValidator()
    {
        RuleFor(r => r.Stage).IsInEnum().WithName("Этап");
        RuleFor(r => r.Temperature).IsInEnum().WithName("Статус");
        RuleFor(r => r.Need).MaximumLength(1000).WithName("Потребность");
        RuleFor(r => r.NextStep).MaximumLength(500).WithName("Следующий шаг");
        RuleFor(r => r.RefusalReason).MaximumLength(500).WithName("Причина отказа");
        RuleFor(r => r.RefusalReason)
            .NotEmpty()
            .When(r => r.Stage == LeadStage.Refused)
            .WithMessage("Укажите причину отказа");
    }
}

public sealed class MarkSaleRequestValidator : AbstractValidator<MarkSaleRequest>
{
    public MarkSaleRequestValidator()
    {
        RuleFor(r => r.Amount).GreaterThan(0).WithMessage("Сумма оплаты должна быть больше нуля");
    }
}

/// <summary>Подключённый канал бизнеса.</summary>
public sealed record ChannelAccountResponse(Guid Id, Channel Channel, string ExternalId, string? DisplayName, string? VerifiedName, DateTimeOffset CreatedAt);

/// <summary>Как сервер получает сообщения Telegram: вебхуком (есть публичный адрес) или опросом getUpdates.</summary>
public enum TelegramReceiveMode
{
    Webhook,
    Polling,
}

/// <summary>
/// Каналы бизнеса. WhatsAppConfigured — заданы ли на сервере ключи Meta; WebhookPath — путь, который вписывается
/// в настройки вебхука приложения Meta после публичного адреса сервера. Токены каналов сюда не попадают.
/// </summary>
public sealed record ChannelsResponse(bool WhatsAppConfigured, string WebhookPath, TelegramReceiveMode TelegramMode, IReadOnlyList<ChannelAccountResponse> Accounts);

/// <summary>Подключить номер WhatsApp по Phone number ID из Meta (WhatsApp → API Setup).</summary>
public sealed record ConnectWhatsAppRequest(string PhoneNumberId);

public sealed class ConnectWhatsAppRequestValidator : AbstractValidator<ConnectWhatsAppRequest>
{
    public ConnectWhatsAppRequestValidator()
    {
        RuleFor(r => r.PhoneNumberId)
            .NotEmpty()
            .Matches("^[0-9]{5,30}$")
            .WithMessage("Phone number ID — это число из раздела WhatsApp → API Setup в Meta, не сам номер телефона");
    }
}

/// <summary>Подключить бота Telegram по токену из @BotFather.</summary>
public sealed record ConnectTelegramRequest(string BotToken);

public sealed class ConnectTelegramRequestValidator : AbstractValidator<ConnectTelegramRequest>
{
    public ConnectTelegramRequestValidator()
    {
        RuleFor(r => r.BotToken)
            .NotEmpty()
            .Must(t => t is not null && System.Text.RegularExpressions.Regex.IsMatch(t.Trim(), "^[0-9]{5,15}:[A-Za-z0-9_-]{30,50}$"))
            .WithMessage("Токен бота выглядит так: 123456789:AA… — его выдаёт @BotFather после команды /newbot");
    }
}
