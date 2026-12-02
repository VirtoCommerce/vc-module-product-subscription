namespace VirtoCommerce.ProductSubscription.Core.Notifications;

/// <summary>The renewal could not be charged: retry information or a request to update the card.</summary>
public class RenewalPaymentFailedEmailNotification() : SubscriptionEmailNotificationBase(nameof(RenewalPaymentFailedEmailNotification))
{
    public bool WillRetry { get; set; }

    /// <summary>When the next automatic attempt is due, in the store's time zone; empty when none is scheduled.</summary>
    public string NextAttemptText { get; set; }
}
