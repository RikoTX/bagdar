using System.Globalization;
using System.Text.Json;
using Bagdar.Domain.Analyses;
using Bagdar.Domain.Conversations;
using Bagdar.Domain.Leads;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Analyses;

/// <summary>
/// Выгрузка списка лидов в Excel или CSV (FR-308). Идёт через проверку человеком (раздел 5): снимок лидов —
/// черновик, после чек-листа и подтверждения его можно скачать. Лиды изменились — подтверждение снова закрывается.
/// Поля — как в карточке лида (FR-306).
/// </summary>
public sealed class LeadsTool(BagdarDbContext db) : IAnalysisTool
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public static readonly IReadOnlyDictionary<LeadStage, string> StageTitles = new Dictionary<LeadStage, string>
    {
        [LeadStage.New] = "Новый лид",
        [LeadStage.InDialog] = "В диалоге",
        [LeadStage.HandedOff] = "Передан продавцу",
        [LeadStage.Ordered] = "Заказ или запись",
        [LeadStage.Paid] = "Оплачено",
        [LeadStage.RepeatSale] = "Повторная продажа",
        [LeadStage.Refused] = "Отказ",
    };

    private static readonly Dictionary<LeadTemperature, string> TemperatureTitles = new Dictionary<LeadTemperature, string>
    {
        [LeadTemperature.Hot] = "Горячий",
        [LeadTemperature.Warm] = "Тёплый",
        [LeadTemperature.Cold] = "Холодный",
    };

    public AnalysisTool Tool => AnalysisTool.Leads;

    public async Task<ToolRun> RunAsync(JsonElement parameters, CancellationToken cancellationToken)
    {
        var rows = await (
                from lead in db.Leads.AsNoTracking()
                join customer in db.Customers.AsNoTracking() on lead.CustomerId equals customer.Id
                join conversation in db.Conversations.AsNoTracking() on lead.ConversationId equals conversation.Id
                orderby lead.CreatedAt, lead.Id
                select new
                {
                    lead.Id,
                    lead.CreatedAt,
                    customer.Name,
                    customer.Phone,
                    customer.TelegramUsername,
                    conversation.Channel,
                    lead.PromoCode,
                    lead.PostId,
                    lead.Need,
                    lead.Temperature,
                    lead.TemperatureReason,
                    lead.Stage,
                    lead.Amount,
                    lead.SellerUserId,
                    lead.NextStep,
                    lead.RefusalReason,
                })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            throw new AnalysisParametersException(new Dictionary<string, string[]>
            {
                ["leads"] = ["Лидов пока нет: они появятся, когда клиенты напишут в подключённые каналы"],
            });
        }

        var sellerIds = rows.Where(r => r.SellerUserId is not null).Select(r => r.SellerUserId!.Value).Distinct().ToList();
        var sellers = await db.Users.AsNoTracking().Where(u => sellerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);

        var postIds = rows.Where(r => r.PostId is not null).Select(r => r.PostId!.Value).Distinct().ToList();
        var topics = await db.Posts.AsNoTracking().Where(p => postIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Topic, cancellationToken);

        var table = rows.Select(r => (IReadOnlyList<AnalysisCell>)
        [
            AnalysisCell.OfText(r.CreatedAt.ToString("dd.MM.yyyy", Ru)),
            AnalysisCell.OfText(r.Name ?? "—"),
            AnalysisCell.OfText(r.Phone ?? (r.TelegramUsername is { } tg ? "@" + tg : "—")),
            AnalysisCell.OfText(r.Channel == Channel.WhatsApp ? "WhatsApp" : r.Channel.ToString()),
            AnalysisCell.OfText(r.PromoCode is { } code
                ? code + (r.PostId is { } post && topics.TryGetValue(post, out var topic) ? $" — {topic}" : string.Empty)
                : "неизвестен"),
            AnalysisCell.OfText(r.Need ?? "—"),
            AnalysisCell.OfText(r.Temperature is { } t ? TemperatureTitles[t] + (r.TemperatureReason is { } why ? $": {why}" : string.Empty) : "—"),
            AnalysisCell.OfText(StageTitles[r.Stage]),
            AnalysisCell.OfNumber(r.Amount),
            AnalysisCell.OfText(r.SellerUserId is { } s && sellers.TryGetValue(s, out var seller) ? seller : "—"),
            AnalysisCell.OfText(r.NextStep ?? "—"),
            AnalysisCell.OfText(r.RefusalReason ?? "—"),
        ]).ToList();

        var paid = rows.Count(r => r.Stage is LeadStage.Paid or LeadStage.RepeatSale);
        var output = new AnalysisOutput(
            [],
            [
                new AnalysisTable(
                    "Лиды",
                    ["Дата", "Имя", "Контакт", "Канал", "Источник", "Потребность", "Статус", "Этап", "Сумма, ₸", "Продавец", "Следующий шаг", "Причина отказа"],
                    table),
            ],
            [
                $"Снимок всех лидов на момент расчёта: {rows.Count}, из них оплачено {paid}",
                "Сумма — по отметкам «Оплачено», которые ставит человек",
                "Источник «неизвестен» — у лида нет кодового слова из публикации",
            ],
            rows.Any(r => r.Phone is not null)
                ? ["В выгрузке есть телефоны клиентов: передавайте файл только тем, кому он нужен для работы"]
                : []);

        var empty = new { };
        return new ToolRun(
            JsonSerializer.Serialize(empty, AnalysisJson.Options),
            [new AnalysisSource("leads", $"Лиды из мини-CRM: {rows.Count}", null)],
            AnalysisJson.InputHash(Tool, empty, rows),
            output);
    }
}
