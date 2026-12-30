using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VirtoCommerce.OrdersModule.Core.Services;
using VirtoCommerce.PaymentModule.Core.Events;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;

namespace VirtoCommerce.ProductSubscription.Data.Handlers;

/// <summary>
/// Gives subscriptions the card that paid their order. The card is recorded after the payment is saved, so the order's
/// subscriptions can be processed before it exists: they then wait, not activated, and the card activates them here.
/// A card saved with a checkout order is linked to the order's subscriptions; a card saved before (paid with again, or
/// saved again) activates the customer's subscriptions whose paid order it was charged for.
/// </summary>
public class StoredPaymentMethodChangedEventHandler(
    ISubscriptionManager subscriptionManager,
    ISubscriptionSearchService subscriptionSearchService,
    ICustomerOrderService customerOrderService,
    ILogger<StoredPaymentMethodChangedEventHandler> logger)
    : IEventHandler<StoredPaymentMethodChangedEvent>
{
    public virtual async Task Handle(StoredPaymentMethodChangedEvent message)
    {
        foreach (var entry in message.ChangedEntries)
        {
            var card = entry.NewEntry;
            if (!IsActiveCustomerCard(card))
            {
                continue;
            }

            var isSavedWithOrder = IsSavedWithOrder(entry);
            if (!isSavedWithOrder && !IsChargedAgain(entry))
            {
                continue;
            }

            try
            {
                if (isSavedWithOrder)
                {
                    await subscriptionManager.LinkStoredPaymentMethodAsync(card);
                }

                await ActivateWaitingSubscriptionsAsync(card);
            }
            catch (Exception ex)
            {
                // Never fail saving the card; the subscriptions keep waiting for it.
                logger.LogError(ex, "Failed to give card {CardId} to the subscriptions it paid for", card.Id);
            }
        }
    }

    private static bool IsActiveCustomerCard(StoredPaymentMethod card)
    {
        return card != null && card.Status == StoredPaymentMethodStatus.Active && !string.IsNullOrEmpty(card.CustomerId);
    }

    /// <summary>A card saved by the payment of a checkout order.</summary>
    private static bool IsSavedWithOrder(GenericChangedEntry<StoredPaymentMethod> entry)
    {
        return entry.EntryState == EntryState.Added && !string.IsNullOrEmpty(entry.NewEntry.InitialOrderId);
    }

    /// <summary>A card saved before that has just paid again, or been saved again.</summary>
    private static bool IsChargedAgain(GenericChangedEntry<StoredPaymentMethod> entry)
    {
        return entry.EntryState == EntryState.Modified && entry.OldEntry?.LastUsedDate != entry.NewEntry.LastUsedDate;
    }

    /// <summary>
    /// The customer's subscriptions waiting for a card: each paid order activates its subscriptions with the card that
    /// paid it, if that is this card (<see cref="ISubscriptionManager.ActivateForOrderAsync"/> finds it).
    /// </summary>
    protected virtual async Task ActivateWaitingSubscriptionsAsync(StoredPaymentMethod card)
    {
        var criteria = AbstractTypeFactory<SubscriptionSearchCriteria>.TryCreateInstance();
        criteria.CustomerId = card.CustomerId;
        criteria.Statuses = [SubscriptionStatus.PendingActivation];
        criteria.Take = ModuleConstants.SearchPageSize;
        var waiting = await subscriptionSearchService.SearchAllAsync(criteria);

        var orderIds = waiting
            .Select(x => x.InitialOrderId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToList();
        if (orderIds.Count == 0)
        {
            return;
        }

        foreach (var order in await customerOrderService.GetAsync(orderIds))
        {
            await subscriptionManager.ActivateForOrderAsync(order);
        }
    }
}
