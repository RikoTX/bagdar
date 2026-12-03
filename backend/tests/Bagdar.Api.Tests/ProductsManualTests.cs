using Bagdar.Api.Contracts;
using Bagdar.Api.Products;

namespace Bagdar.Api.Tests;

/// <summary>Ручное добавление и правка товара (FR-102, FR-103): те же ограничения и тот же ключ товара, что при импорте.</summary>
public class ProductsManualTests
{
    private static readonly ProductRequestValidator Validator = new();

    private static ProductRequest Request(
        string name = "Платье",
        string? variant = null,
        long price = 12_000,
        long cost = 7_000,
        string? description = null) =>
        new(name, variant, price, cost, true, description);

    [Fact]
    public void FilledProductPasses()
    {
        Assert.True(Validator.Validate(Request(variant: "красное, 42", description: "хлопок")).IsValid);
        Assert.True(Validator.Validate(Request(price: 0, cost: 0)).IsValid);
    }

    [Fact]
    public void NameIsRequiredAndLimited()
    {
        Assert.False(Validator.Validate(Request(name: "  ")).IsValid);
        Assert.False(Validator.Validate(Request(name: new string('а', CatalogParser.MaxNameLength + 1))).IsValid);
        Assert.False(Validator.Validate(Request(variant: new string('а', CatalogParser.MaxNameLength + 1))).IsValid);
    }

    [Fact]
    public void NegativeMoneyIsRejected()
    {
        var price = Validator.Validate(Request(price: -1));
        var cost = Validator.Validate(Request(cost: -1));

        Assert.Contains(price.Errors, e => e.PropertyName == nameof(ProductRequest.Price));
        Assert.Contains(cost.Errors, e => e.PropertyName == nameof(ProductRequest.DirectCost));
    }

    [Fact]
    public void DescriptionIsLimited()
    {
        Assert.False(Validator.Validate(Request(description: new string('а', CatalogParser.MaxDescriptionLength + 1))).IsValid);
    }

    [Fact]
    public void ManualAndImportedProductsShareTheKey()
    {
        // Ручной ввод и импорт сравнивают товары одинаково: регистр и лишние пробелы не важны
        Assert.Equal(
            CatalogParser.ProductKey("  Платье   летнее ", " красное "),
            CatalogParser.ProductKey("платье летнее", "Красное"));
        Assert.NotEqual(CatalogParser.ProductKey("Платье", null), CatalogParser.ProductKey("Платье", "красное"));
    }
}
