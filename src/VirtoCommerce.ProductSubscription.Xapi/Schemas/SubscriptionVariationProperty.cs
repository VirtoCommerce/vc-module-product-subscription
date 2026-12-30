using System;
using System.Collections.Generic;
using System.Linq;
using VirtoCommerce.CatalogModule.Core.Model;

namespace VirtoCommerce.ProductSubscription.Xapi.Schemas;

/// <summary>One property that tells a variation from its siblings ("Color: Red"), in the customer's language.</summary>
public record SubscriptionVariationProperty(string Name, string Label, string Value)
{
    /// <summary>
    /// The variation properties of <paramref name="product"/> with a value, in their display order. Empty for a product
    /// that is not a variation, so a product without variations shows nothing new.
    /// </summary>
    public static IList<SubscriptionVariationProperty> FromProduct(CatalogProduct product, string cultureName)
    {
        if (product == null || string.IsNullOrEmpty(product.MainProductId) || product.Properties == null)
        {
            return [];
        }

        return product.Properties
            .Where(x => x != null && !x.Hidden && x.Type == PropertyType.Variation)
            .OrderBy(x => x.DisplayOrder ?? int.MaxValue)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new SubscriptionVariationProperty(x.Name, LabelOf(x, cultureName), ValueOf(x, cultureName)))
            .Where(x => !string.IsNullOrEmpty(x.Value))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .ToList();
    }

    private static string LabelOf(Property property, string cultureName)
    {
        var names = property.DisplayNames?.Where(x => !string.IsNullOrEmpty(x.Name)).ToList() ?? [];
        var label = PickForCulture(names, x => x.LanguageCode, cultureName).Select(x => x.Name).FirstOrDefault();
        return string.IsNullOrEmpty(label) ? property.Name : label;
    }

    /// <summary>A multilingual or dictionary property has a value per language: the customer's, else the neutral one.</summary>
    private static string ValueOf(Property property, string cultureName)
    {
        var values = property.Values?.Where(x => !string.IsNullOrEmpty(TextOf(x))).ToList() ?? [];
        var texts = PickForCulture(values, x => x.LanguageCode, cultureName)
            .Select(TextOf)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return texts.Count > 0 ? string.Join(", ", texts) : null;
    }

    private static string TextOf(PropertyValue value)
    {
        var text = value?.Value?.ToString();
        return string.IsNullOrWhiteSpace(text) ? value?.Alias : text;
    }

    /// <summary>The items in <paramref name="cultureName"/>, else in its language ("pt" for "pt-BR"), else with no language, else all.</summary>
    private static IEnumerable<T> PickForCulture<T>(IList<T> items, Func<T, string> languageOf, string cultureName)
    {
        if (!string.IsNullOrEmpty(cultureName))
        {
            var exact = items.Where(x => string.Equals(languageOf(x), cultureName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count > 0)
            {
                return exact;
            }

            var language = cultureName.Split('-')[0];
            var sameLanguage = items.Where(x => string.Equals(languageOf(x)?.Split('-')[0], language, StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameLanguage.Count > 0)
            {
                return sameLanguage;
            }
        }

        var neutral = items.Where(x => string.IsNullOrEmpty(languageOf(x))).ToList();
        return neutral.Count > 0 ? neutral : items;
    }
}
