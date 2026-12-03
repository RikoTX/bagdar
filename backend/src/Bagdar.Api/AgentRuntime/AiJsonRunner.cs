using Bagdar.Agent.Llm;
using Bagdar.Domain.Agent;
using Bagdar.Infrastructure.Persistence;

namespace Bagdar.Api.AgentRuntime;

/// <summary>Итог вызова модели с проверкой: значение, если ответ прошёл проверку, иначе причина для человека.</summary>
public sealed record AiOutcome<T>(T? Value, string? Failure, string? Model)
    where T : class
{
    public bool Succeeded => Value is not null;
}

/// <summary>
/// Вызов модели для задач команды (выводы анализа, контент-план, предложения партнёрам) по конвейеру 7.1:
/// JSON-ответ → проверка на сервере → один повтор с ошибками → иначе отказ. Каждая попытка пишется в ai_calls.
/// Записи журнала добавляются в контекст; сохраняет вызывающий вместе со своим результатом.
/// </summary>
public sealed class AiJsonRunner(BagdarDbContext db, ILlmClient llm)
{
    public const string NotConfigured = "Модель ИИ не подключена на сервере: выводы появятся, когда в .env будут заданы Llm__BaseUrl, Llm__ApiKey и Llm__Model";
    public const string Unavailable = "Модель ИИ сейчас недоступна, попробуйте позже";
    public const string FailedChecks = "ИИ дважды ответил с нарушениями правил проверки, поэтому его текст не показан";

    public bool IsConfigured => llm.IsConfigured;

    /// <param name="context">Для чего вызов, в журнал ai_calls: analysis_explain, content_plan, partner_proposal.</param>
    /// <param name="messages">Сообщения первой попытки.</param>
    /// <param name="check">Разбор и проверка ответа: значение и список ошибок.</param>
    /// <param name="retry">Сообщения повтора по прошлому ответу и ошибкам.</param>
    /// <param name="ct">Отмена.</param>
    public async Task<AiOutcome<T>> RunAsync<T>(
        string context,
        IReadOnlyList<LlmMessage> messages,
        Func<string, (T? Value, IReadOnlyList<string> Errors)> check,
        Func<string, IReadOnlyList<string>, IReadOnlyList<LlmMessage>> retry,
        CancellationToken ct)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(retry);
        if (!llm.IsConfigured)
        {
            return new AiOutcome<T>(null, NotConfigured, null);
        }

        var current = messages;
        string? model = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            LlmResponse response;
            try
            {
                response = await llm.CompleteJsonAsync(current, ct);
            }
            catch (LlmException e)
            {
                Log(context, attempt, null, false, e.Message);
                return new AiOutcome<T>(null, Unavailable, model);
            }

            model = response.Model;
            var (value, errors) = check(response.Content);
            var passed = value is not null && errors.Count == 0;
            Log(context, attempt, response, passed, errors.Count > 0 ? string.Join("; ", errors) : null);
            if (passed)
            {
                return new AiOutcome<T>(value, null, model);
            }

            current = retry(response.Content, errors);
        }

        return new AiOutcome<T>(null, FailedChecks, model);
    }

    private void Log(string context, int attempt, LlmResponse? response, bool passed, string? errors) =>
        db.AiCalls.Add(new AiCall
        {
            Context = context,
            Model = response?.Model ?? llm.Model ?? "unknown",
            Attempt = attempt,
            InputTokens = response?.InputTokens ?? 0,
            OutputTokens = response?.OutputTokens ?? 0,
            LatencyMs = (int)(response?.Latency.TotalMilliseconds ?? 0),
            Passed = passed,
            Errors = errors is { Length: > 2000 } ? errors[..2000] : errors,
        });
}
