using System;
using System.Linq;
using VirtoCommerce.ProductSubscription.Core.Exceptions;

namespace VirtoCommerce.ProductSubscription.Core.Models;

/// <summary>
/// Whether a customer can skip a delivery, and if not, why. A skip names the delivery the customer saw, so a page left
/// open while the delivery changed is refused with the reason, never applied to another delivery.
/// </summary>
public static class SubscriptionSkipRules
{
    /// <summary>The share of an interval, before a delivery, in which an order placed is that delivery's own.</summary>
    private const double OwnOrderWindowShare = 0.5;

    /// <summary>A minute of slack absorbs date serialization; a real move (a skip, a change) is at least a day.</summary>
    private static readonly TimeSpan _sameDateSlack = TimeSpan.FromMinutes(1);

    public static string[] SkippableStatuses { get; } = [SubscriptionStatus.Active, SubscriptionStatus.PastDue];

    /// <summary>Throws the refusal for a skip of the subscription's delivery dated <paramref name="expectedNextOrderDate"/>.</summary>
    public static void EnsureCanSkip(Subscription subscription, DateTime? expectedNextOrderDate)
    {
        var reason = GetRefusalReason(subscription, expectedNextOrderDate);
        if (reason != null)
        {
            throw new SubscriptionOperationException(GetMessage(reason), reason);
        }
    }

    /// <summary>Throws the refusal for a skip of a renewal (a prepared delivery) that is no longer open.</summary>
    public static void EnsureCanSkip(Renewal renewal)
    {
        var reason = GetRefusalReason(renewal);
        if (reason != null)
        {
            throw new SubscriptionOperationException(GetMessage(reason), reason);
        }
    }

    /// <summary>
    /// One of <see cref="SubscriptionErrorReasons"/>, or null when the delivery can be skipped. Without a date (an old
    /// client) only the status is checked.
    /// </summary>
    public static string GetRefusalReason(Subscription subscription, DateTime? expectedNextOrderDate)
    {
        if (!SkippableStatuses.Contains(subscription.Status))
        {
            return SubscriptionErrorReasons.SubscriptionNotActive;
        }

        if (expectedNextOrderDate == null)
        {
            return null;
        }

        var shown = ToUtc(expectedNextOrderDate.Value);
        var current = ToUtc(subscription.NextOrderDate);
        if (IsSameDate(shown, current))
        {
            return null;
        }

        if (current > shown)
        {
            // An order placed in the second half of the interval before the shown delivery is that delivery's order
            // (scheduled, or "Order now" from another tab); the previous delivery's order is placed around its start.
            var interval = SubscriptionSchedule.AddInterval(shown, subscription.IntervalUnit, subscription.IntervalCount) - shown;
            if (subscription.LastOrderDate != null && ToUtc(subscription.LastOrderDate.Value) > shown - (interval * OwnOrderWindowShare))
            {
                return SubscriptionErrorReasons.DeliveryAlreadyOrdered;
            }

            // Moved on by exactly one interval with no order: the shown delivery was skipped.
            var afterSkip = SubscriptionSchedule.AddInterval(shown, subscription.IntervalUnit, subscription.IntervalCount, subscription.EffectiveAnchorDay);
            if (subscription.SkipCount > 0 && IsSameDate(afterSkip, current))
            {
                return SubscriptionErrorReasons.DeliveryAlreadySkipped;
            }
        }

        return SubscriptionErrorReasons.DeliveryDateChanged;
    }

    /// <summary>One of <see cref="SubscriptionErrorReasons"/>, or null while the renewal's order is not placed yet.</summary>
    public static string GetRefusalReason(Renewal renewal)
    {
        if (RenewalState.BeforeOrder.Contains(renewal.State))
        {
            return null;
        }

        return renewal.State switch
        {
            RenewalState.Skipped => SubscriptionErrorReasons.DeliveryAlreadySkipped,
            RenewalState.Cancelled => SubscriptionErrorReasons.DeliveryCancelled,
            RenewalState.Failed when string.IsNullOrEmpty(renewal.OrderId) => SubscriptionErrorReasons.DeliveryFailed,
            _ => SubscriptionErrorReasons.DeliveryAlreadyOrdered,
        };
    }

    /// <summary>The English text of a refusal: for logs and the back office; the storefront translates the reason.</summary>
    public static string GetMessage(string reason) => reason switch
    {
        SubscriptionErrorReasons.SubscriptionNotActive => "This subscription is not active, so it has no delivery to skip.",
        SubscriptionErrorReasons.DeliveryAlreadySkipped => "This delivery has already been skipped.",
        SubscriptionErrorReasons.DeliveryAlreadyOrdered => "The order for this delivery has already been placed, so it can no longer be skipped.",
        SubscriptionErrorReasons.DeliveryCancelled => "This delivery has been cancelled, so there is nothing to skip.",
        SubscriptionErrorReasons.DeliveryFailed => "This delivery could not be ordered, so there is nothing to skip.",
        _ => "The next delivery has changed since this page was opened. Refresh the page and try again.",
    };

    private static bool IsSameDate(DateTime left, DateTime right) => (left - right).Duration() < _sameDateSlack;

    private static DateTime ToUtc(DateTime date) => date.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : date.ToUniversalTime();
}
