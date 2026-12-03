using System.Collections.Generic;
using FluentAssertions;
using VirtoCommerce.CatalogModule.Core.Model;
using VirtoCommerce.ProductSubscription.Xapi.Schemas;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Xapi;

/// <summary>A subscribed variation shows the properties that tell it from its siblings, as the cart does.</summary>
[Trait("Category", "Unit")]
public class SubscriptionVariationPropertyTests
{
    private static Property CreateProperty(string name, PropertyType type, params PropertyValue[] values)
    {
        return new Property { Name = name, Type = type, Values = new List<PropertyValue>(values) };
    }

    private static PropertyValue CreateValue(object value, string languageCode = null, string alias = null)
    {
        return new PropertyValue { Value = value, LanguageCode = languageCode, Alias = alias };
    }

    private static CatalogProduct CreateVariation(params Property[] properties)
    {
        return new CatalogProduct { Id = "shirt-red-m", MainProductId = "shirt", Properties = new List<Property>(properties) };
    }

    [Fact]
    public void FromProduct_Variation_ReturnsItsVariationPropertiesOnly()
    {
        var product = CreateVariation(
            CreateProperty("Color", PropertyType.Variation, CreateValue("Red")),
            CreateProperty("Size", PropertyType.Variation, CreateValue("M")),
            CreateProperty("Brand", PropertyType.Product, CreateValue("Acme")));

        var result = SubscriptionVariationProperty.FromProduct(product, "en-US");

        result.Should().Equal(
            new SubscriptionVariationProperty("Color", "Color", "Red"),
            new SubscriptionVariationProperty("Size", "Size", "M"));
    }

    [Fact]
    public void FromProduct_ProductWithoutVariations_ReturnsNothing()
    {
        var product = new CatalogProduct
        {
            Id = "mug",
            Properties = [CreateProperty("Color", PropertyType.Variation, CreateValue("White"))],
        };

        SubscriptionVariationProperty.FromProduct(product, "en-US").Should().BeEmpty();
        SubscriptionVariationProperty.FromProduct(null, "en-US").Should().BeEmpty();
    }

    [Fact]
    public void FromProduct_SkipsHiddenAndEmptyProperties()
    {
        var hidden = CreateProperty("Internal", PropertyType.Variation, CreateValue("x"));
        hidden.Hidden = true;
        var product = CreateVariation(
            hidden,
            CreateProperty("Size", PropertyType.Variation),
            CreateProperty("Color", PropertyType.Variation, CreateValue("Red")));

        var result = SubscriptionVariationProperty.FromProduct(product, "en-US");

        result.Should().ContainSingle().Which.Name.Should().Be("Color");
    }

    [Fact]
    public void FromProduct_UsesTheCulturesLabelAndValue()
    {
        var color = CreateProperty(
            "Color",
            PropertyType.Variation,
            CreateValue("Red", "en-US"),
            CreateValue("Vermelho", "pt-BR"));
        color.DisplayNames =
        [
            new PropertyDisplayName { LanguageCode = "en-US", Name = "Colour" },
            new PropertyDisplayName { LanguageCode = "pt-BR", Name = "Cor" },
        ];

        var result = SubscriptionVariationProperty.FromProduct(CreateVariation(color), "pt-BR");

        result.Should().Equal(new SubscriptionVariationProperty("Color", "Cor", "Vermelho"));
    }

    [Fact]
    public void FromProduct_FallsBackToTheLanguageThenToTheNeutralValue()
    {
        var color = CreateProperty("Color", PropertyType.Variation, CreateValue("Vermelho", "pt-PT"), CreateValue("Red", "en-US"));
        var size = CreateProperty("Size", PropertyType.Variation, CreateValue("M"));

        var result = SubscriptionVariationProperty.FromProduct(CreateVariation(color, size), "pt-BR");

        result.Should().Equal(
            new SubscriptionVariationProperty("Color", "Color", "Vermelho"),
            new SubscriptionVariationProperty("Size", "Size", "M"));
    }

    [Fact]
    public void FromProduct_JoinsSeveralValues_AndUsesTheAliasWhenThereIsNoValue()
    {
        var finish = CreateProperty("Finish", PropertyType.Variation, CreateValue("Matte"), CreateValue("Satin"));
        var color = CreateProperty("Color", PropertyType.Variation, CreateValue(null, alias: "Navy"));

        var result = SubscriptionVariationProperty.FromProduct(CreateVariation(finish, color), null);

        result.Should().Equal(
            new SubscriptionVariationProperty("Color", "Color", "Navy"),
            new SubscriptionVariationProperty("Finish", "Finish", "Matte, Satin"));
    }

    [Fact]
    public void FromProduct_KeepsTheCatalogsDisplayOrder()
    {
        var size = CreateProperty("Size", PropertyType.Variation, CreateValue("M"));
        size.DisplayOrder = 1;
        var color = CreateProperty("Color", PropertyType.Variation, CreateValue("Red"));
        color.DisplayOrder = 2;

        var result = SubscriptionVariationProperty.FromProduct(CreateVariation(color, size), "en-US");

        result.Should().HaveCount(2);
        result[0].Name.Should().Be("Size");
        result[1].Name.Should().Be("Color");
    }
}
