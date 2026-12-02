using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Inbox;
using Bagdar.Domain.Conversations;
using Bagdar.Infrastructure.Channels;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Channels.WhatsApp;
using Bagdar.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.Controllers;

/// <summary>Подключение каналов (11). Только владелец.</summary>
[Route("api/v1/channels")]
[Authorize(Policy = Policies.ManageChannelsUsersLimits)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class ChannelsController(
    ChannelsService channels,
    IValidator<ConnectWhatsAppRequest> connectValidator,
    IValidator<ConnectTelegramRequest> telegramValidator) : ModuleControllerBase
{
    [HttpGet]
    [ProducesResponseType<ChannelsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken) =>
        Ok(await channels.ListAsync(cancellationToken));

    /// <summary>Подключить номер WhatsApp по Phone number ID. Сервер проверяет номер в Meta.</summary>
    [HttpPost("whatsapp")]
    [ProducesResponseType<ChannelAccountResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ConnectWhatsAppAsync(ConnectWhatsAppRequest request, CancellationToken cancellationToken)
    {
        var validation = await connectValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await channels.ConnectWhatsAppAsync(request.PhoneNumberId, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    /// <summary>Подключить бота Telegram по токену из @BotFather. Сервер проверяет токен в Telegram и хранит его зашифрованным.</summary>
    [HttpPost("telegram")]
    [ProducesResponseType<ChannelAccountResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway, "application/problem+json")]
    public async Task<IActionResult> ConnectTelegramAsync(ConnectTelegramRequest request, CancellationToken cancellationToken)
    {
        var validation = await telegramValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return ValidationFailed(validation);
        }

        var result = await channels.ConnectTelegramAsync(request.BotToken, CurrentUserId, cancellationToken);
        return result.Error is { } error ? Problem(error) : StatusCode(StatusCodes.Status201Created, result.Value);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DisconnectAsync(Guid id, CancellationToken cancellationToken) =>
        await channels.DisconnectAsync(id, CurrentUserId, cancellationToken) is { } error ? Problem(error) : NoContent();
}

/// <summary>
/// Вебхуки каналов (11): проверить подпись, сохранить сырое событие, сразу ответить 200, обработать в фоне,
/// отсечь повтор по идентификатору сообщения. Без входа — Meta не передаёт сессию.
/// </summary>
[Route("api/v1/webhooks")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Webhook)]
public sealed class WebhooksController(
    IOptions<WhatsAppOptions> whatsAppOptions,
    IOptions<TelegramOptions> telegramOptions,
    BagdarDbContext db,
    WebhookSignal signal) : ModuleControllerBase
{
    /// <summary>Подтверждение вебхука при подключении в Meta: вернуть hub.challenge, если verify_token совпал.</summary>
    [HttpGet("whatsapp")]
    [Produces("text/plain")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/plain")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public IActionResult VerifyWhatsApp(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var options = whatsAppOptions.Value;
        if (!options.IsConfigured)
        {
            return CodedProblem(StatusCodes.Status503ServiceUnavailable, ProblemCodes.ChannelNotConfigured, "WhatsApp не настроен на сервере");
        }

        var tokenMatches = verifyToken is not null && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(verifyToken), Encoding.UTF8.GetBytes(options.VerifyToken!));
        if (mode != "subscribe" || !tokenMatches || string.IsNullOrEmpty(challenge))
        {
            return CodedProblem(StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Неверный verify_token");
        }

        return Content(challenge, "text/plain");
    }

    /// <summary>Событие WhatsApp: подпись X-Hub-Signature-256 обязательна. Ответ 200 сразу, разбор — в фоне.</summary>
    [HttpPost("whatsapp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> WhatsAppAsync(CancellationToken cancellationToken)
    {
        var options = whatsAppOptions.Value;
        if (!options.IsConfigured)
        {
            return CodedProblem(StatusCodes.Status503ServiceUnavailable, ProblemCodes.ChannelNotConfigured, "WhatsApp не настроен на сервере");
        }

        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();

        if (!WhatsAppWebhook.IsSignatureValid(body, Request.Headers["X-Hub-Signature-256"], options.AppSecret!))
        {
            return CodedProblem(StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated, "Подпись вебхука не совпала");
        }

        db.WebhookEvents.Add(new WebhookEvent
        {
            Channel = Channel.WhatsApp,
            Payload = Encoding.UTF8.GetString(body),
            Status = WebhookEventStatus.Pending,
        });
        await db.SaveChangesAsync(cancellationToken);
        signal.Notify();
        return Ok();
    }

    [HttpGet("instagram")]
    public IActionResult VerifyInstagram() => NotImplementedYet("API-WEBHOOKS", "CH-11.4");

    [HttpPost("instagram")]
    public IActionResult Instagram() => NotImplementedYet("API-WEBHOOKS", "CH-11.4", "CH-11.8");

    /// <summary>
    /// Событие Telegram (CH-11.6): секрет в адресе и тот же секрет в заголовке X-Telegram-Bot-Api-Secret-Token.
    /// По хешу секрета находится бот бизнеса. Ответ 200 сразу, разбор — в фоне.
    /// </summary>
    [HttpPost("telegram/{secret}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> TelegramAsync(string secret, CancellationToken cancellationToken)
    {
        if (!telegramOptions.Value.UsesWebhook)
        {
            return CodedProblem(StatusCodes.Status404NotFound, ProblemCodes.NotFound, "Telegram на этом сервере работает опросом, вебхук выключен");
        }

        var header = Request.Headers["X-Telegram-Bot-Api-Secret-Token"].ToString();
        var headerMatches = CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header), Encoding.UTF8.GetBytes(secret));
        var hash = ChannelSecrets.Hash(secret);
        var account = headerMatches
            ? await db.ChannelAccounts.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(a => a.Channel == Channel.Telegram && a.WebhookSecretHash == hash, cancellationToken)
            : null;
        if (account is null)
        {
            return CodedProblem(StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated, "Секрет вебхука Telegram не совпал");
        }

        using var update = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        db.WebhookEvents.Add(new WebhookEvent
        {
            Channel = Channel.Telegram,
            Payload = TelegramUpdate.Wrap(account.Id, update.RootElement),
            Status = WebhookEventStatus.Pending,
        });
        await db.SaveChangesAsync(cancellationToken);
        signal.Notify();
        return Ok();
    }
}

/// <summary>Чат-симулятор (11). Решение 02.12.2026: не делаем, сразу WhatsApp — эндпоинт остаётся заглушкой.</summary>
[Route("api/v1/simulator")]
public sealed class SimulatorController : ModuleControllerBase
{
    [HttpPost("messages")]
    public IActionResult Send() => NotImplementedYet("API-SIMULATOR", "CH-11.2");
}
