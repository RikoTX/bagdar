using System.Globalization;
using Bagdar.Api.Knowledge;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bagdar.Api.AgentRuntime;

/// <summary>Факты бизнеса строками для задач ИИ команды: профиль, товары, действующие акции.</summary>
public sealed record BusinessFactSheet(string BusinessName, string? City, IReadOnlyList<string> Lines, bool HasActivePromotions);

/// <summary>Собирает из базы то, что ИИ может знать о бизнесе. Чего здесь нет, модель не знает и не должна придумывать.</summary>
public sealed class BusinessFacts(BagdarDbContext db, TimeProvider timeProvider, IOptions<RegionOptions> region)
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    /// <param name="maxProducts">Сколько товаров включить: модели нужен ассортимент, а не весь каталог.</param>
    /// <param name="ct">Отмена.</param>
    public async Task<BusinessFactSheet> LoadAsync(int maxProducts, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().SingleAsync(ct);
        var lines = new List<string> { $"Название: {business.Name}" };
        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                lines.Add($"{label}: {value.Trim()}");
            }
        }

        Add("Ниша", business.Niche);
        Add("Город", business.City);
        Add("Доставка", business.Delivery);
        Add("Оплата", business.Payment);
        Add("Instagram", business.InstagramUsername is { } ig ? "@" + ig : null);

        var products = await db.Products.AsNoTracking().Where(p => p.Active)
            .OrderBy(p => p.Name).ThenBy(p => p.Variant)
            .Take(maxProducts)
            .Select(p => new { p.Name, p.Variant, p.Price, p.InStock })
            .ToListAsync(ct);
        foreach (var p in products)
        {
            lines.Add($"Товар: {p.Name}{(p.Variant is { } v ? $", {v}" : string.Empty)} — {p.Price.ToString("#,0", Ru)} ₸{(p.InStock ? string.Empty : ", нет в наличии")}");
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(region.Value.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
        var promotions = (await db.Promotions.AsNoTracking().ToListAsync(ct))
            .Where(p => KnowledgeService.StatusOn(p.StartsOn, p.EndsOn, today) == Contracts.PromotionStatus.Active)
            .ToList();
        foreach (var p in promotions)
        {
            lines.Add($"Акция «{p.Title}»: {p.Terms}{(p.EndsOn is { } end ? $" (до {end.ToString("dd.MM.yyyy", Ru)})" : string.Empty)}");
        }

        return new BusinessFactSheet(business.Name, business.City, lines, promotions.Count > 0);
    }
}
