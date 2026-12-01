const string FrontendCors = "frontend";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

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
        .AllowAnyMethod());
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Bagdar API v1"));
}

app.UseCors(FrontendCors);
app.UseAuthorization();
app.MapControllers();

app.Run();
