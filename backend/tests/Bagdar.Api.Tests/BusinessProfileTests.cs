using Bagdar.Api.Contracts;
using Bagdar.Api.Knowledge;
using Bagdar.Api.Profile;
using Bagdar.Domain.Businesses;

namespace Bagdar.Api.Tests;

/// <summary>Профиль бизнеса (FR-101, FR-106), FAQ (FR-104) и акции (7.4): форматы, проверки, даты изменения полей.</summary>
public class BusinessProfileTests
{
    [Theory]
    [InlineData("+7 700 123 45 67", "+77001234567")]
    [InlineData("8 (700) 123-45-67", "+77001234567")]
    [InlineData("87001234567", "+77001234567")]
    [InlineData("77001234567", "+77001234567")]
    [InlineData("700 123 45 67", "+77001234567")]
    [InlineData("+998 90 123 45 67", "+998901234567")]
    public void NormalizesPhones(string input, string expected)
    {
        Assert.Equal(expected, ContactFormats.NormalizePhone(input));
    }

    [Theory]
    [InlineData("123")]
    [InlineData("8 700 abc 45 67")]
    [InlineData("7+7001234567")]
    [InlineData("+0 700 123 45 67")]
    public void RejectsBadPhones(string input)
    {
        Assert.Null(ContactFormats.NormalizePhone(input));
    }

    [Theory]
    [InlineData("@Shop.Astana", "shop.astana")]
    [InlineData("shop_astana", "shop_astana")]
    [InlineData("instagram.com/shop.astana/", "shop.astana")]
    [InlineData("https://www.instagram.com/shop.astana?igsh=abc", "shop.astana")]
    public void NormalizesInstagram(string input, string expected)
    {
        Assert.Equal(expected, ContactFormats.NormalizeInstagram(input));
    }

    [Theory]
    [InlineData("@shop astana")]
    [InlineData("https://instagram.com/shop.astana/reels/123")]
    [InlineData("facebook.com/shop")]
    [InlineData("shop.")]
    public void RejectsBadInstagram(string input)
    {
        Assert.Null(ContactFormats.NormalizeInstagram(input));
    }

    [Theory]
    [InlineData("@shop_astana", "shop_astana")]
    [InlineData("t.me/ShopBot", "ShopBot")]
    [InlineData("https://telegram.me/shop_astana", "shop_astana")]
    public void NormalizesTelegram(string input, string expected)
    {
        Assert.Equal(expected, ContactFormats.NormalizeTelegram(input));
    }

    [Theory]
    [InlineData("@shop")]
    [InlineData("1shop_astana")]
    [InlineData("t.me/joinchat/abc")]
    public void RejectsBadTelegram(string input)
    {
        Assert.Null(ContactFormats.NormalizeTelegram(input));
    }

    [Fact]
    public void FullWeekScheduleIsValidAndSerializedInOrder()
    {
        var week = Week();
        week.Reverse();

        Assert.Null(BusinessSchedule.Validate(week));

        var restored = BusinessSchedule.Deserialize(BusinessSchedule.Serialize(week))!;
        Assert.Equal(BusinessSchedule.Days, restored.Select(d => d.Day));
        Assert.Equal(new ScheduleDayDto("sun", true, null, null), restored[6]);
    }

    [Fact]
    public void ScheduleNeedsAllSevenDays()
    {
        Assert.NotNull(BusinessSchedule.Validate(Week().Take(6).ToList()));
    }

    [Theory]
    [InlineData("10:00", "10:00")]
    [InlineData("20:00", "10:00")]
    [InlineData("9:00", "18:00")]
    [InlineData("10:00", "24:00")]
    [InlineData(null, "18:00")]
    public void RejectsBadWorkingHours(string? opens, string? closes)
    {
        var week = Week();
        week[0] = new ScheduleDayDto("mon", false, opens, closes);

        Assert.StartsWith("Понедельник", BusinessSchedule.Validate(week), StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileValidatorAcceptsFilledProfile()
    {
        var request = new UpdateBusinessProfileRequest(
            "Магазин одежды", "Женская одежда", "Астана", "8 700 123 45 67", "@shop.astana", "t.me/shop_astana",
            Week(), "Курьером по Астане", "Kaspi, наличные", BusinessTone.Formal, ["ru", "kk"]);

        Assert.True(new UpdateBusinessProfileRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void ProfileValidatorRejectsBadContactsAndLanguages()
    {
        var request = new UpdateBusinessProfileRequest(
            "", null, null, "123", "@shop astana", "@shop", null, null, null, null, ["ru", "en"]);

        var errors = new UpdateBusinessProfileRequestValidator().Validate(request).Errors.Select(e => e.PropertyName).ToHashSet();

        Assert.Equal(["Instagram", "Languages", "Name", "Telegram", "WhatsAppNumber"], errors.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OnlyChangedFieldsAreReported()
    {
        var business = new Business { Name = "Магазин", City = "Астана", Languages = ["ru"] };
        var before = BusinessProfileFields.Snapshot(business);

        business.City = "Астана";
        business.Delivery = "Курьером";
        business.Languages = ["ru", "kk"];

        Assert.Equal(
            [BusinessProfileFields.Delivery, BusinessProfileFields.Languages],
            BusinessProfileFields.Changed(before, BusinessProfileFields.Snapshot(business)).Order());
    }

    [Fact]
    public void ClearingAFieldCountsAsChange()
    {
        var business = new Business { Name = "Магазин", Payment = "Kaspi" };
        var before = BusinessProfileFields.Snapshot(business);

        business.Payment = null;

        Assert.Equal([BusinessProfileFields.Payment], BusinessProfileFields.Changed(before, BusinessProfileFields.Snapshot(business)));
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-31", "2026-12-02", PromotionStatus.Active)]
    [InlineData("2026-12-02", "2026-12-02", "2026-12-02", PromotionStatus.Active)]
    [InlineData("2026-12-03", null, "2026-12-02", PromotionStatus.Scheduled)]
    [InlineData(null, "2026-12-01", "2026-12-02", PromotionStatus.Ended)]
    [InlineData(null, null, "2026-12-02", PromotionStatus.Active)]
    public void PromotionStatusUsesInclusiveDates(string? starts, string? ends, string today, PromotionStatus expected)
    {
        Assert.Equal(expected, KnowledgeService.StatusOn(Date(starts), Date(ends), DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void PromotionCannotEndBeforeItStarts()
    {
        var request = new PromotionRequest("Скидка 10%", "На второе платье", new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1));

        Assert.False(new PromotionRequestValidator().Validate(request).IsValid);
    }

    [Theory]
    [InlineData("ru", true)]
    [InlineData("kk", true)]
    [InlineData("en", false)]
    public void FaqLanguageIsRuOrKk(string language, bool valid)
    {
        var request = new FaqItemRequest("Есть доставка?", "Да, по Астане", language);

        Assert.Equal(valid, new FaqItemRequestValidator().Validate(request).IsValid);
    }

    private static List<ScheduleDayDto> Week() =>
    [
        new("mon", false, "10:00", "20:00"),
        new("tue", false, "10:00", "20:00"),
        new("wed", false, "10:00", "20:00"),
        new("thu", false, "10:00", "20:00"),
        new("fri", false, "10:00", "21:00"),
        new("sat", false, "11:00", "19:00"),
        new("sun", true, "11:00", "18:00"),
    ];

    private static DateOnly? Date(string? value) =>
        value is null ? null : DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
