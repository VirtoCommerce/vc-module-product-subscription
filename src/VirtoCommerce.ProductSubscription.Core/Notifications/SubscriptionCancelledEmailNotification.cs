namespace VirtoCommerce.ProductSubscription.Core.Notifications;

/// <summary>Confirmation that a subscription was cancelled.</summary>
public class SubscriptionCancelledEmailNotification() : SubscriptionEmailNotificationBase(nameof(SubscriptionCancelledEmailNotification))
{
    /// <summary>The store cancelled it (the back office), not the customer.</summary>
    public bool IsCancelledByStore { get; set; }
}
