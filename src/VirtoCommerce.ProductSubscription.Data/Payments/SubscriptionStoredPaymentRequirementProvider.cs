using System.Linq;
using System.Threading.Tasks;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;

namespace VirtoCommerce.ProductSubscription.Data.Payments;

/// <summary>
/// An order that started subscriptions must leave a saved card behind: the renewals charge it. The rule is the server's,
/// so it holds wherever the order is paid: the checkout, the order's payment page in another browser tab, or the API.
/// </summary>
public class SubscriptionStoredPaymentRequirementProvider(ISubscriptionSearchService subscriptionSearchService) : IStoredPaymentRequirementProvider
{
    public virtual async Task<StoredPaymentRequirement> GetRequirementAsync(StoredPaymentContext context)
    {
        if (string.IsNullOrEmpty(context?.OrderId))
        {
            return StoredPaymentRequirement.NotRequired;
        }

        var criteria = AbstractTypeFactory<SubscriptionSearchCriteria>.TryCreateInstance();
        criteria.InitialOrderId = context.OrderId;
        criteria.Statuses = [SubscriptionStatus.PendingActivation, SubscriptionStatus.Active, SubscriptionStatus.Paused, SubscriptionStatus.PastDue];
        criteria.Take = 1;

        var subscription = (await subscriptionSearchService.SearchAsync(criteria)).Results.FirstOrDefault();
        return subscription == null
            ? StoredPaymentRequirement.NotRequired
            : StoredPaymentRequirement.Required(subscription.ConsentId, "A subscription in this order will charge this card for its next orders.");
    }
}
