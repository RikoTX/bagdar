using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Bagdar.Api.Analyses;
using Bagdar.Api.Auth;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Members;
using Bagdar.Api.Products;
using Bagdar.Api.Profile;
using Bagdar.Api.Sales;
using Bagdar.Domain.Common;
using Bagdar.Infrastructure;
using Bagdar.Infrastructure.Identity;
using Bagdar.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

const string FrontendCors = "frontend";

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
        "ConnectionStrings:Bagdar не задан. Локально: dotnet user-secrets set \"ConnectionStrings:Bagdar\" \"...\" в папке src/Bagdar.Api; на сервере — переменная ConnectionStrings__Bagdar.");
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IBusinessContext, HttpBusinessContext>();
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddScoped<IAnalysisTool, MarketTool>();
builder.Services.AddScoped<IAnalysisTool, UnitEconomicsTool>();
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddScoped<MembersService>();
builder.Services.AddScoped<ProductsService>();
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<BusinessProfileService>();
builder.Services.AddScoped<KnowledgeService>();
builder.Services
    .AddOptions<RegionOptions>()
    .Bind(builder.Configuration.GetSection(RegionOptions.SectionName))
    .Validate(o => RegionOptions.IsValidTimeZone(o.TimeZoneId), $"{RegionOptions.SectionName}:TimeZoneId должен быть часовым поясом IANA, например Asia/Almaty.")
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

var app = builder.Build();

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

await app.RunAsync();
