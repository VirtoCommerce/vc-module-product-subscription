using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;

namespace VirtoCommerce.ProductSubscription.Data.Services;

public class SubscriptionTermsService(IStoreService storeService) : ISubscriptionTermsService
{
    /// <summary>
    /// The terms in <paramref name="languageCode"/>: the store's "SubscriptionTermsText" dynamic property in that language,
    /// else in the store default language, else the "Subscription terms text" setting, else the module's default text.
    /// </summary>
    public virtual async Task<SubscriptionTerms> GetTermsAsync(string storeId, string languageCode = null)
    {
        var store = await storeService.GetNoCloneAsync(storeId);
        return GetTerms(store, languageCode);
    }

    public virtual async Task<IList<SubscriptionTerms>> GetTermsInAllLanguagesAsync(string storeId)
    {
        var store = await storeService.GetNoCloneAsync(storeId);
        var languageCodes = new[] { store?.DefaultLanguage }
            .Concat(store?.Languages ?? [])
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        return languageCodes
            .Select(x => GetTerms(store, x))
            .Append(GetTerms(store, languageCode: null))
            .DistinctBy(x => x.Hash)
            .ToList();
    }

    protected virtual SubscriptionTerms GetTerms(Store store, string languageCode)
    {
        var version = store?.Settings.GetValue<string>(ModuleConstants.Settings.Store.TermsVersion) ?? (string)ModuleConstants.Settings.Store.TermsVersion.DefaultValue;
        var text = GetLocalizedText(store, languageCode)
            ?? GetLocalizedText(store, store?.DefaultLanguage)
            ?? store?.Settings.GetValue<string>(ModuleConstants.Settings.Store.TermsText);
        if (string.IsNullOrWhiteSpace(text))
        {
            text = ModuleConstants.Settings.DefaultTermsText;
        }

        return new SubscriptionTerms
        {
            Version = version,
            Text = text,
            Hash = ComputeHash(text),
        };
    }

    public static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text ?? string.Empty));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>The store's own terms in this language, or null when it has none (an empty value counts as none).</summary>
    protected virtual string GetLocalizedText(Store store, string languageCode)
    {
        if (store?.DynamicProperties == null || string.IsNullOrEmpty(languageCode))
        {
            return null;
        }

        var property = ModuleConstants.DynamicProperties.TermsText;
        return store.DynamicProperties
            .Where(x => x.Id == property.Id || string.Equals(x.Name, property.Name, StringComparison.OrdinalIgnoreCase))
            .SelectMany(x => x.Values ?? [])
            .Where(x => string.Equals(x.Locale, languageCode, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Value as string)
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
    }
}
