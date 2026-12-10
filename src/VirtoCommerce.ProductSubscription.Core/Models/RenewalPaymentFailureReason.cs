namespace VirtoCommerce.ProductSubscription.Core.Models;

/// <summary>
/// Why the payment of a renewal order failed, as the buyer sees it on the order and the delivery: a short list of
/// stable codes the storefront translates. The detailed <see cref="RenewalErrorCode"/> stays for the admin, the logs and
/// the emails. The order's payment is <c>Declined</c> in every one of these cases (see the renewal processor).
/// </summary>
public static class RenewalPaymentFailureReason
{
    /// <summary>The card was declined. With a retry scheduled, the platform or the payment provider charges it again.</summary>
    public const string CardDeclined = "CARD_DECLINED";

    /// <summary>Every retry after a temporary decline was declined too.</summary>
    public const string RetriesExhausted = "RETRIES_EXHAUSTED";

    /// <summary>The subscription has no card that can be charged: the saved card is no longer active or there is none.</summary>
    public const string NoCard = "NO_CARD";

    /// <summary>Any other failure (the payment wasn't confirmed in time, the provider couldn't be reached, …).</summary>
    public const string PaymentFailed = "PAYMENT_FAILED";

    public static string[] All { get; } = [CardDeclined, RetriesExhausted, NoCard, PaymentFailed];

    /// <summary>
    /// The buyer-facing reason the renewal's payment failed, or null when it didn't (yet): a renewal that waits for the
    /// buyer to confirm the payment (3-D Secure) or for a retry after a provider outage has no failure to show.
    /// </summary>
    public static string Of(Renewal renewal)
    {
        if (renewal?.State == RenewalState.RetryScheduled)
        {
            return OfRetry(renewal.LastErrorCode);
        }

        return renewal?.State == RenewalState.Failed ? OfFailure(renewal.LastErrorCode) : null;
    }

    /// <summary>A retry is a failure to show only when the card was declined; a provider outage is not.</summary>
    private static string OfRetry(string errorCode)
    {
        return errorCode is RenewalErrorCode.CardDeclinedWillRetry or RenewalErrorCode.CardDeclinedProviderRetry
            ? CardDeclined
            : null;
    }

    private static string OfFailure(string errorCode)
    {
        return errorCode switch
        {
            RenewalErrorCode.CardDeclined or RenewalErrorCode.CardDeclinedOnCapture => CardDeclined,
            RenewalErrorCode.RetriesExhausted => RetriesExhausted,
            RenewalErrorCode.CardNeedsUpdate or RenewalErrorCode.CardRequired => NoCard,
            _ => PaymentFailed,
        };
    }

    /// <summary>Whether the declined payment is charged again automatically (by the platform or the payment provider).</summary>
    public static bool IsRetryScheduled(Renewal renewal)
    {
        return Of(renewal) != null && renewal.State == RenewalState.RetryScheduled;
    }
}
