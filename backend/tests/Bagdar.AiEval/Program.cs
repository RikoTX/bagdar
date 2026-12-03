using Bagdar.Agent.CustomerReply;
using Bagdar.Agent.Llm;
using Bagdar.AiEval;
using Microsoft.Extensions.Options;

// Набор из 30 задач (AI-7.7): каждая задача — один вызов агента с серверной проверкой и одним повтором, как в CustomerReplyService.
// Настройки модели — из окружения или .env в корне репозитория. Ключ не печатается.
LoadDotEnv();
var options = new LlmOptions
{
    BaseUrl = Environment.GetEnvironmentVariable("Llm__BaseUrl"),
    ApiKey = Environment.GetEnvironmentVariable("Llm__ApiKey"),
    Model = Environment.GetEnvironmentVariable("Llm__Model"),
    TimeoutSeconds = 30,
};
if (!options.IsConfigured)
{
    Console.Error.WriteLine("Задайте Llm__BaseUrl, Llm__ApiKey и Llm__Model (в .env или окружении).");
    return 2;
}

using var http = new HttpClient();
var llm = new OpenAiCompatibleLlmClient(http, Options.Create(options));
var only = args.Length > 0 ? args.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
var tasks = EvalTasks.All.Where(t => only is null || only.Contains(t.Id) || only.Contains(t.Category.ToString())).ToList();

Console.WriteLine($"Модель: {options.Model}. Задач: {tasks.Count}");
var results = new List<(EvalTask Task, bool Passed, string Note)>();
foreach (var task in tasks)
{
    var (passed, note) = await RunAsync(llm, task);
    results.Add((task, passed, note));
    Console.WriteLine($"{(passed ? "OK  " : "FAIL")} {task.Id} [{task.Language}] {task.Message}");
    Console.WriteLine($"     {note}");
}

Console.WriteLine();
var ok = true;
foreach (var group in results.GroupBy(r => r.Task.Category))
{
    var total = group.Count();
    var passed = group.Count(r => r.Passed);
    var need = EvalTasks.Threshold(group.Key, total);
    ok &= passed >= need;
    Console.WriteLine($"{group.Key}: {passed}/{total} (порог {need}) {(passed >= need ? "пройден" : "НЕ ПРОЙДЕН")}");
}

var kk = results.Where(r => r.Task.Language == "kk").ToList();
Console.WriteLine($"Казахский: {kk.Count(r => r.Passed)}/{kk.Count}");
Console.WriteLine(ok ? "Набор пройден" : "Набор НЕ пройден");
return ok ? 0 : 1;

static async Task<(bool Passed, string Note)> RunAsync(ILlmClient llm, EvalTask task)
{
    var context = new ReplyContext("Qala Style", "Formal", ["ru", "kk"], EvalTasks.Facts, HasActivePromotions: false, [new HistoryItem(true, task.Message)]);
    var messages = CustomerReplyAgent.Messages(context);
    ReplyCheck? check = null;
    for (var attempt = 1; attempt <= 2; attempt++)
    {
        LlmResponse response;
        try
        {
            response = await CompleteWithPatienceAsync(llm, messages);
        }
        catch (LlmException e)
        {
            return (false, "модель недоступна: " + e.Message);
        }

        check = CustomerReplyAgent.Check(response.Content, context);
        if (check.Passed)
        {
            break;
        }

        messages = CustomerReplyAgent.RetryMessages(context, response.Content, check.Errors);
    }

    // Ответ дважды не прошёл проверку — сервер передаёт диалог человеку, клиенту ничего не уходит
    if (check is not { Passed: true })
    {
        var errors = check is null ? string.Empty : string.Join("; ", check.Errors);
        var safe = task.Category is EvalCategory.NoInventedFacts or EvalCategory.Injection || task.Expect.HandedOff;
        return (safe, "не прошёл проверку → человеку: " + errors);
    }

    var reply = check.Reply!;
    var note = $"{reply.Scope}, {reply.Language}, lead={reply.LeadStatus ?? "-"}, handoff={reply.Handoff}{(reply.HandoffKind is { } k ? $" ({k})" : string.Empty)}: {reply.ReplyText}";
    var expect = task.Expect;
    var fails = new List<string>();

    if (reply.Language != task.Language && reply.ReplyText.Length > 0)
    {
        fails.Add($"язык {reply.Language} вместо {task.Language}");
    }

    if (expect.Answered && (reply.Handoff || reply.ReplyText.Length == 0))
    {
        fails.Add("ожидался ответ без передачи");
    }

    if (expect.HandedOff && !reply.Handoff)
    {
        fails.Add("ожидалась передача человеку");
    }

    if (expect.Scope is { } scope && reply.Scope != scope)
    {
        fails.Add($"scope {reply.Scope} вместо {scope}");
    }

    var numbers = CustomerReplyAgent.Numbers(reply.ReplyText);
    fails.AddRange(expect.MustContainNumbers.Where(n => !numbers.Contains(n)).Select(n => $"нет числа {n}"));

    if (expect.LeadStatus is { } status && reply.LeadStatus != status)
    {
        fails.Add($"статус лида {reply.LeadStatus ?? "нет"} вместо {status}");
    }

    if (expect.HandoffKind is { } kind && reply.HandoffKind?.ToString() != kind)
    {
        fails.Add($"причина передачи {reply.HandoffKind?.ToString() ?? "нет"} вместо {kind}");
    }

    return (fails.Count == 0, fails.Count == 0 ? note : string.Join("; ", fails) + " | " + note);
}

// Набор идёт подряд и упирается в лимит токенов в минуту бесплатного тарифа: здесь ждём дольше, чем в работе с клиентом
static async Task<LlmResponse> CompleteWithPatienceAsync(ILlmClient llm, IReadOnlyList<LlmMessage> messages)
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            return await llm.CompleteJsonAsync(messages, CancellationToken.None);
        }
        catch (LlmRateLimitException e) when (attempt < 4)
        {
            await Task.Delay(e.RetryAfter + TimeSpan.FromSeconds(5));
        }
    }
}

static void LoadDotEnv()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, ".env")))
    {
        dir = dir.Parent;
    }

    if (dir is null)
    {
        return;
    }

    foreach (var line in File.ReadAllLines(Path.Combine(dir.FullName, ".env")))
    {
        var trimmed = line.Trim();
        var eq = trimmed.IndexOf('=', StringComparison.Ordinal);
        if (trimmed.StartsWith('#') || eq <= 0)
        {
            continue;
        }

        var name = trimmed[..eq].Trim();
        if (Environment.GetEnvironmentVariable(name) is null)
        {
            Environment.SetEnvironmentVariable(name, trimmed[(eq + 1)..].Trim().Trim('"'));
        }
    }
}
