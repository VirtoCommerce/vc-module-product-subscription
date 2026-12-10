using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Notifications;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Xapi.Queries;

namespace VirtoCommerce.ProductSubscription.Xapi.Commands;

/// <summary>
/// Pause, cancel or skip several subscriptions in one call and send one email listing them all. Every subscription is
/// checked first (the customer owns it, the store allows the action, its status allows it), so a refused one changes nothing.
/// </summary>
public class ProductSubscriptionsCommandHandler(
    ISubscriptionService subscriptionService,
    ISubscriptionManager subscriptionManager,
    ISubscriptionCustomerActionsService customerActionsService,
    ISubscriptionNotificationService notificationService)
    : IRequestHandler<PauseProductSubscriptionsCommand, IList<Subscription>>,
        IRequestHandler<CancelProductSubscriptionsCommand, IList<Subscription>>,
        IRequestHandler<SkipProductSubscriptionsCommand, IList<Subscription>>
{
    /// <summary>The statuses <see cref="ISubscriptionManager.PauseAsync"/> accepts.</summary>
    protected static readonly string[] PausableStatuses = [SubscriptionStatus.Active, SubscriptionStatus.PastDue];

    public virtual Task<IList<Subscription>> Handle(PauseProductSubscriptionsCommand request, CancellationToken cancellationToken)
        => CommandErrors.Run(async () =>
        {
            var before = await EnsureAllowedAsync(request.UserId, request.SubscriptionIds, actions => actions.CanPause);

            // Every subscription is checked before any is paused, so one already paused or cancelled leaves the others as they were.
            var notPausable = before.FirstOrDefault(x => !PausableStatuses.Contains(x.Status));
            if (notPausable != null)
            {
                throw new SubscriptionOperationException($"This action isn't available for a subscription that is {notPausable.Status}.");
            }

            var result = new List<Subscription>();
            foreach (var id in request.SubscriptionIds.Distinct())
            {
                result.Add(await subscriptionManager.PauseAsync(id, request.ResumeDate, notify: false));
            }

            await notificationService.SendAsync<SubscriptionPausedEmailNotification>(result);
            return (IList<Subscription>)result;
        });

    public virtual Task<IList<Subscription>> Handle(CancelProductSubscriptionsCommand request, CancellationToken cancellationToken)
        => CommandErrors.Run(async () =>
        {
            var before = await EnsureAllowedAsync(request.UserId, request.SubscriptionIds, _ => true);
            var alreadyCancelled = before.Where(x => x.Status == SubscriptionStatus.Cancelled).Select(x => x.Id).ToHashSet();

            var result = new List<Subscription>();
            foreach (var id in request.SubscriptionIds.Distinct())
            {
                result.Add(await subscriptionManager.CancelAsync(id, request.Reason, byStore: false, notify: false));
            }

            // A subscription cancelled before this call is returned as it is, but the email lists only the ones cancelled now.
            var cancelledNow = result.Where(x => !alreadyCancelled.Contains(x.Id)).ToList();
            if (cancelledNow.Count > 0)
            {
                await notificationService.SendAsync<SubscriptionCancelledEmailNotification>(cancelledNow);
            }

            return (IList<Subscription>)result;
        });

    public virtual Task<IList<Subscription>> Handle(SkipProductSubscriptionsCommand request, CancellationToken cancellationToken)
        => CommandErrors.Run(async () =>
        {
            var items = request.Items.GroupBy(x => x.SubscriptionId).Select(x => x.First()).ToList();
            var before = await EnsureAllowedAsync(request.UserId, items.Select(x => x.SubscriptionId).ToList(), actions => actions.CanSkip);

            // Every delivery is checked before any is skipped, so a stale one leaves the others as they were.
            foreach (var item in items)
            {
                SubscriptionSkipRules.EnsureCanSkip(before.First(x => x.Id == item.SubscriptionId), item.ExpectedNextOrderDate);
            }

            var result = new List<Subscription>();
            foreach (var item in items)
            {
                result.Add(await subscriptionManager.SkipNextAsync(item.SubscriptionId, item.ExpectedNextOrderDate, notify: false));
            }

            // The skipped delivery: the earliest date the subscriptions had before the skip (one delivery, one date).
            var skippedDate = before.Min(x => x.NextOrderDate);
            await notificationService.SendAsync<DeliverySkippedEmailNotification>(result, configure: x => x.SkippedDate = skippedDate);
            return (IList<Subscription>)result;
        });

    /// <summary>The customer owns every subscription and the store allows the action for each; returns them as they are now.</summary>
    protected virtual async Task<IList<Subscription>> EnsureAllowedAsync(string userId, IList<string> subscriptionIds, Func<SubscriptionCustomerActions, bool> isAllowed)
    {
        var ids = subscriptionIds?.Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList() ?? [];
        if (ids.Count == 0)
        {
            throw new SubscriptionOperationException("No subscriptions given.");
        }

        var subscriptions = await subscriptionService.GetNoCloneAsync(ids);
        if (subscriptions.Count != ids.Count)
        {
            throw new SubscriptionOperationException("Subscription not found.");
        }

        foreach (var subscription in subscriptions)
        {
            AccessGuard.EnsureOwner(userId, subscription.CustomerId);
            if (!isAllowed(await customerActionsService.GetAsync(subscription.StoreId)))
            {
                throw new SubscriptionActionDisabledException();
            }
        }

        return subscriptions.ToList();
    }
}
