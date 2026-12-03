using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Bagdar.Agent.Llm;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Analyses;
using Bagdar.Api.Auth;
using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Home;
using Bagdar.Api.Inbox;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Members;
using Bagdar.Api.Products;
using Bagdar.Api.Profile;
using Bagdar.Api.Sales;
using Bagdar.Domain.Common;
using Bagdar.Infrastructure;
using Bagdar.Infrastructure.Channels.Telegram;
using Bagdar.Infrastructure.Channels.WhatsApp;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

const string FrontendCors = "frontend";

// Настройки окружения и секреты из файла .env в корне репозитория, если он есть (ищется вверх от текущей папки).
// Переменные, уже заданные в окружении сервера, главнее файла: NoClobber их не перезаписывает.
DotNetEnv.Env.TraversePath().NoClobber().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

// База данных (ARCH-03). Строка подключения — только из секретов или переменных окружения, без значения по умолчанию.
var connectionString = builder.Configuration.GetConnectionString("Bagdar");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings__Bagdar не задан. Добавьте его в файл .env в корне репозитория (пример — .env.example) или в переменные окружения сервера.");
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpBusinessContext>();
builder.Services.AddScoped<IBusinessContext>(sp => sp.GetRequiredService<HttpBusinessContext>());
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddScoped<IAnalysisTool, MarketTool>();
builder.Services.AddScoped<IAnalysisTool, UnitEconomicsTool>();
builder.Services.AddScoped<IAnalysisTool, CompetitorsTool>();
builder.Services.AddScoped<IAnalysisTool, SalesTool>();
builder.Services.AddScoped<IAnalysisTool, Bagdar.Api.Sales.SegmentsTool>();
builder.Services.AddScoped<IAnalysisTool, LeadsTool>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddScoped<Bagdar.Api.AgentRuntime.AiJsonRunner>();
builder.Services.AddScoped<Bagdar.Api.AgentRuntime.BusinessFacts>();
builder.Services.AddScoped<Bagdar.Api.Market.MarketService>();
builder.Services.AddScoped<Bagdar.Api.Content.ContentService>();
builder.Services.AddScoped<Bagdar.Api.Assistant.AssistantService>();
builder.Services.AddScoped<MembersService>();
builder.Services.AddScoped<ProductsService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<BusinessProfileService>();
builder.Services.AddScoped<KnowledgeService>();

// Входящие, мини-CRM и каналы (6.2, 6.3, раздел 11)
builder.Services.AddSignalR();
builder.Services.AddScoped<InboxNotifier>();
builder.Services.AddScoped<InboxService>();
builder.Services.AddScoped<SellerHintsService>();
builder.Services.AddScoped<Bagdar.Api.Crisis.CrisisService>();
builder.Services.AddScoped<LeadsService>();
builder.Services.AddScoped<ExpensesService>();
builder.Services.AddScoped<Bagdar.Api.Playbooks.PlaybooksService>();
builder.Services.AddScoped<Bagdar.Api.Playbooks.LimitsService>();
builder.Services.AddScoped<ReportsService>();
builder.Services.AddScoped<HomeService>();
builder.Services.AddScoped<ChannelsService>();
builder.Services.AddScoped<InboundMessageStore>();
builder.Services.AddScoped<InboundWhatsAppHandler>();
builder.Services.AddScoped<InboundTelegramHandler>();
builder.Services.AddScoped<TelegramWebhooks>();
builder.Services.AddSingleton<WebhookSignal>();
builder.Services.AddHostedService<WebhookProcessor>();
builder.Services.AddHostedService<TelegramReceiver>();

// ИИ-агент (раздел 7): модель за ILlmClient — Claude через SDK Anthropic, ключ и модель из .env (Llm__ApiKey, Llm__Model)
builder.Services
    .AddOptions<LlmOptions>()
    .Bind(builder.Configuration.GetSection(LlmOptions.SectionName))
    .Validate(o => o.IsConsistent, $"{LlmOptions.SectionName}: задайте ApiKey и Model вместе или ни одного (тогда агент выключен).")
    .Validate(o => o.TimeoutSeconds > 0, $"{LlmOptions.SectionName}:TimeoutSeconds должен быть больше нуля.")
    .ValidateOnStart();
builder.Services.AddSingleton<ILlmClient, AnthropicLlmClient>();
builder.Services.AddSingleton<AgentWorkList>();
builder.Services.AddScoped<CustomerReplyService>();
builder.Services.AddHostedService<AgentProcessor>();
builder.Services
    .AddOptions<WhatsAppOptions>()
    .Bind(builder.Configuration.GetSection(WhatsAppOptions.SectionName))
    .Validate(o => Uri.TryCreate(o.GraphBaseUrl, UriKind.Absolute, out _), $"{WhatsAppOptions.SectionName}:GraphBaseUrl должен быть адресом Graph API.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.GraphApiVersion), $"{WhatsAppOptions.SectionName}:GraphApiVersion не задан.")
    .Validate(
        o => o.IsConsistent,
        $"{WhatsAppOptions.SectionName}: задайте все три секрета AccessToken, AppSecret и VerifyToken или ни одного (тогда WhatsApp выключен).")
    .ValidateOnStart();
builder.Services
    .AddOptions<TelegramOptions>()
    .Bind(builder.Configuration.GetSection(TelegramOptions.SectionName))
    .Validate(o => Uri.TryCreate(o.ApiBaseUrl, UriKind.Absolute, out _), $"{TelegramOptions.SectionName}:ApiBaseUrl должен быть адресом Bot API.")
    .Validate(
        o => !o.UsesWebhook || (Uri.TryCreate(o.WebhookBaseUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps),
        $"{TelegramOptions.SectionName}:WebhookBaseUrl должен быть публичным HTTPS-адресом API или пустым (тогда опрос getUpdates).")
    .Validate(o => o.PollTimeoutSeconds is > 0 and <= 50, $"{TelegramOptions.SectionName}:PollTimeoutSeconds — от 1 до 50 секунд.")
    .ValidateOnStart();
builder.Services
    .AddOptions<HintsOptions>()
    .Bind(builder.Configuration.GetSection(HintsOptions.SectionName))
    .Validate(o => o.SilentAfterHours > 0, $"{HintsOptions.SectionName}:SilentAfterHours должен быть больше нуля.")
    .Validate(o => o.AgentAnswersInSummary > 0, $"{HintsOptions.SectionName}:AgentAnswersInSummary должен быть больше нуля.")
    .ValidateOnStart();
builder.Services
    .AddOptions<RegionOptions>()
    .Bind(builder.Configuration.GetSection(RegionOptions.SectionName))
    .Validate(o => RegionOptions.IsValidTimeZone(o.TimeZoneId), $"{RegionOptions.SectionName}:TimeZoneId должен быть часовым поясом IANA, например Asia/Almaty.")
    .ValidateOnStart();
builder.Services
    .AddOptions<RfmOptions>()
    .Bind(builder.Configuration.GetSection(RfmOptions.SectionName))
    .Validate(o => o.IsValid(), $"{RfmOptions.SectionName}: нужны ActiveMaxDays ≥ 0, LoyalMinPurchases ≥ 2 и LapsingAfterDays ≥ ActiveMaxDays (раздел 8.3 ТЗ).")
    .ValidateOnStart();
builder.Services
    .AddOptions<InvitationOptions>()
    .Bind(builder.Configuration.GetSection(InvitationOptions.SectionName))
    .Validate(o => o.LifetimeHours > 0, $"{InvitationOptions.SectionName}:LifetimeHours должен быть больше нуля.")
    .ValidateOnStart();

// Вход и роли (ARCH-06): ASP.NET Core Identity, cookie-сессия, бизнес и роль из membership.
builder.Services
    .AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = PasswordRules.MinLength;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<BagdarDbContext>()
    .AddSignInManager()
    .AddClaimsPrincipalFactory<BagdarClaimsPrincipalFactory>();

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "bagdar.session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;

    // API отвечает кодами 401/403 в формате ProblemDetails, а не редиректом на страницу входа.
    options.Events.OnRedirectToLogin = context => ApiProblems.WriteAsync(
        context.HttpContext, StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated, "Нужно войти в систему");
    options.Events.OnRedirectToAccessDenied = context => ApiProblems.WriteAsync(
        context.HttpContext, StatusCodes.Status403Forbidden, ProblemCodes.ForbiddenRole, "Недостаточно прав для этого действия");
});

// Метка безопасности проверяется на каждом запросе: удалённый из команды или сменивший роль
// пользователь теряет старую сессию сразу, а не через 30 минут по умолчанию.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

builder.Services.AddAuthorization(options => options.AddBagdarPolicies());

// Ограничение частоты попыток входа и регистрации по IP (NFR-10). Значения — из RateLimiting:{политика}.
foreach (var policyName in RateLimitPolicies.All)
{
    builder.Services
        .AddOptions<FixedWindowLimitOptions>(policyName)
        .Bind(builder.Configuration.GetSection($"{RateLimitPolicies.SectionName}:{policyName}"))
        .Validate(o => o.PermitLimit > 0 && o.WindowSeconds > 0, $"{RateLimitPolicies.SectionName}:{policyName}: PermitLimit и WindowSeconds должны быть больше нуля.")
        .ValidateOnStart();
}

builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = (context, _) => new ValueTask(ApiProblems.WriteAsync(
        context.HttpContext, StatusCodes.Status429TooManyRequests, ProblemCodes.TooManyRequests, "Слишком много попыток, повторите позже"));

    foreach (var policyName in RateLimitPolicies.All)
    {
        options.AddPolicy(policyName, httpContext =>
        {
            var limits = httpContext.RequestServices.GetRequiredService<IOptionsMonitor<FixedWindowLimitOptions>>().Get(policyName);
            return RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.PermitLimit,
                    Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                    QueueLimit = 0,
                });
        });
    }
});

// Адреса фронтенда берутся только из конфигурации (appsettings.{Environment}.json или переменные окружения Cors__Origins__0 ...)
var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>();
if (allowedOrigins is not { Length: > 0 })
{
    throw new InvalidOperationException(
        "Cors:Origins не задан. Укажите адреса фронтенда в appsettings.{Environment}.json или в переменных окружения Cors__Origins__0.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCors, policy => policy
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

// За обратным прокси (Nginx на сервере): IP клиента для лимитов и https для secure-cookie берём из X-Forwarded-*.
// Порт API открыт только на 127.0.0.1, поэтому заголовки может прислать только свой прокси.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Bagdar API v1"));
}

app.UseCors(FrontendCors);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.MapHub<InboxHub>(InboxHub.Path);

await app.RunAsync();
