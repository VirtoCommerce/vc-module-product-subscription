namespace VirtoCommerce.ProductSubscription.Core.Exceptions;

/// <summary>
/// Codes of the reasons a subscription action is refused, sent with the error so a storefront can say it in the
/// customer's language. A refusal without a code shows the server's message.
/// </summary>
public static class SubscriptionErrorReasons
{
    /// <summary>The product has another line in the cart that isn't subscribed (another configuration of it).</summary>
    public const string ProductInCartMoreThanOnce = "PRODUCT_IN_CART_MORE_THAN_ONCE";

    /// <summary>The product has no price of its own (the parent of variations): a variation is subscribed instead.</summary>
    public const string NoOwnPrice = "NO_OWN_PRICE";

    /// <summary>
    /// The store changed the subscription terms after the customer opened them: the consent is for the text on screen,
    /// so the storefront shows the new text and asks for consent again.
    /// </summary>
    public const string TermsChanged = "TERMS_CHANGED";

    // Why a skip is refused. They come from a page opened before the delivery changed (in another tab, by the
    // scheduler or by the store), so the storefront says what happened and shows the delivery as it is now.

    /// <summary>The delivery the customer saw has already been skipped.</summary>
    public const string DeliveryAlreadySkipped = "DELIVERY_ALREADY_SKIPPED";

    /// <summary>The order for the delivery the customer saw has already been placed.</summary>
    public const string DeliveryAlreadyOrdered = "DELIVERY_ALREADY_ORDERED";

    /// <summary>The delivery the customer saw has been cancelled (the subscription was paused or cancelled, or the store cancelled it).</summary>
    public const string DeliveryCancelled = "DELIVERY_CANCELLED";

    /// <summary>The delivery the customer saw failed before its order was placed.</summary>
    public const string DeliveryFailed = "DELIVERY_FAILED";

    /// <summary>The next delivery has another date than the one the customer saw (the date or frequency was changed).</summary>
    public const string DeliveryDateChanged = "DELIVERY_DATE_CHANGED";

    /// <summary>The subscription is no longer active (paused, cancelled or not activated), so it has no delivery to skip.</summary>
    public const string SubscriptionNotActive = "SUBSCRIPTION_NOT_ACTIVE";
}
