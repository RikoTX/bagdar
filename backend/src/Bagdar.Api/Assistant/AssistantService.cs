using Bagdar.Agent.Assistant;
using Bagdar.Agent.Privacy;
using Bagdar.Api.Analyses;
using Bagdar.Api.AgentRuntime;
using Bagdar.Api.Contracts;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Assistant;

/// <summary>
/// Помощник для команды (FR-1401, FR-1402): ответ по данным бизнеса и готовым метрикам, предложение инструмента,
/// вежливый отказ на посторонние вопросы. Конвейер 7.1: обезличивание → JSON-ответ → проверка сервером → журнал ai_calls.
/// </summary>
public sealed class AssistantService(BagdarDbContext db, AiJsonRunner ai, BusinessFacts facts, AnalysisService analyses)
{
    private const int MaxProducts = 30;
    private const int MaxFaq = 30;

    public async Task<AssistantMessageResponse> AskAsync(AssistantMessageRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var sheet = await facts.LoadAsync(MaxProducts, ct);
        var metrics = await analyses.MetricsDigestAsync(ct);
        var faq = await db.FaqItems.AsNoTracking()
            .OrderBy(f => f.CreatedAt)
            .Take(MaxFaq)
            .Select(f => "Вопрос: " + f.Question + " Ответ: " + f.Answer)
            .ToListAsync(ct);

        // Телефоны и email из вопроса и истории не уходят модели (13.2)
        var anonymizer = new Anonymizer();
        var context = new AssistantContext(
            sheet.BusinessName,
            sheet.Lines,
            metrics,
            faq,
            (request.History ?? []).Select(t => new AssistantTurn(t.Role, anonymizer.Mask(t.Text, []))).ToList(),
            anonymizer.Mask(request.Message.Trim(), []));

        var outcome = await ai.RunAsync(
            "assistant",
            TeamAssistantAgent.Messages(context),
            output => TeamAssistantAgent.Check(output, context),
            (previous, errors) => TeamAssistantAgent.RetryMessages(context, previous, errors),
            ct);
        await db.SaveChangesAsync(ct);

        return outcome.Value switch
        {
            null => new AssistantMessageResponse(null, null, false, outcome.Failure),
            { Declined: true } => new AssistantMessageResponse(TeamAssistantAgent.DeclineText, null, true, null),
            { } answer => new AssistantMessageResponse(anonymizer.Unmask(answer.Text!), answer.Tool, false, null),
        };
    }
}
