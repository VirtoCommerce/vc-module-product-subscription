using System.Collections.Generic;
using System.Threading.Tasks;
using VirtoCommerce.ProductSubscription.Core.Models;

namespace VirtoCommerce.ProductSubscription.Core.Services;

/// <summary>
/// Store-level subscription terms (auto-renewal disclosure) the customer agrees to at checkout.
/// </summary>
public interface ISubscriptionTermsService
{
    /// <summary>
    /// The terms in <paramref name="languageCode"/> (a culture name such as "pt-BR"), falling back to the store default
    /// language, then to the store's "Subscription terms text" setting. Each language's text has its own hash.
    /// </summary>
    Task<SubscriptionTerms> GetTermsAsync(string storeId, string languageCode = null);

    /// <summary>
    /// The current terms in every store language (and the fallback text), one entry per distinct text: a consent is to
    /// the current terms when its hash is one of theirs.
    /// </summary>
    Task<IList<SubscriptionTerms>> GetTermsInAllLanguagesAsync(string storeId);
}
