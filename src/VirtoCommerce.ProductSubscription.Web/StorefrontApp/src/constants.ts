export const MODULE_ID = "VirtoCommerce.ProductSubscription";
export const ENABLED_KEY = "ProductSubscription.Enabled";

/**
 * The store's public "Customer actions" settings: what a customer may do with a subscription from the storefront.
 * The defaults are the backend's, used while a store has no value of its own. Cancelling has no setting: always allowed.
 */
export const CUSTOMER_ACTION_SETTINGS = {
  canSkip: { name: "ProductSubscription.Customer.AllowSkip", defaultValue: false },
  canPause: { name: "ProductSubscription.Customer.AllowPause", defaultValue: true },
  canChangePaymentMethod: { name: "ProductSubscription.Customer.AllowChangePaymentMethod", defaultValue: false },
  canOrderNow: { name: "ProductSubscription.Customer.AllowOrderNow", defaultValue: false },
} as const;

/** Type name of the backend's mock stored-card payment method (development, demos and CI only). */
export const MOCK_PAYMENT_TYPE_NAME = "MockStoredCardPaymentMethod";
export const MOCK_PAYMENT_CODE = "MockStoredCardPaymentMethod";

/** Test cards understood by the mock payment method. Never real card ranges. */
export const MOCK_TEST_CARDS = [
  { number: "4000000000004242", key: "success" },
  { number: "4000000000003220", key: "three_ds_on_save" },
  { number: "4000000000003184", key: "three_ds_on_renewal" },
  { number: "4000000000009995", key: "insufficient_funds" },
  { number: "4000000000000069", key: "expired" },
  { number: "5100000000000021", key: "recurring_cancelled" },
] as const;

export const THREE_DS_ON_SAVE_LAST4 = "3220";
export const THREE_DS_ON_RENEWAL_LAST4 = "3184";

/** Renewal states that need the customer: shown under "Needs your attention". */
export const ATTENTION_RENEWAL_STATES: ReadonlySet<string> = new Set([
  "ReviewRequired",
  "PaymentActionRequired",
  "RetryScheduled",
  "Failed",
]);

export const SUBSCRIPTIONS_ROUTE_NAME = "ProductSubscriptions";
export const SUBSCRIPTIONS_ROUTE_PATH = "subscriptions";
/** A subscription had its own page before; links to it in sent emails and bookmarks open it on the list instead. */
export const LEGACY_SUBSCRIPTION_ROUTE_NAME = "ProductSubscriptionLegacyLink";
export const LEGACY_SUBSCRIPTION_ROUTE_PATH = "subscriptions/:subscriptionId";
export const HOW_IT_WORKS_ROUTE_NAME = "SubscribeAndSaveHowItWorks";
export const HOW_IT_WORKS_ROUTE_PATH = "/how-subscriptions-work";

/** The checkout guard that holds Place order until the subscription terms are accepted. */
export const TERMS_GUARD_ID = "product-subscription-terms";

/** The state of a delivery the server hasn't prepared yet (no renewal): built on the page from the subscriptions. */
export const UPCOMING_DELIVERY_STATE = "Upcoming";
/** The id prefix of a delivery built on the page from subscriptions. */
export const UPCOMING_ID_PREFIX = "upcoming-";

/** `?action=change-card` on the Subscriptions page (with `?subscription=<id>`) opens the card picker for that delivery. */
export const CHANGE_CARD_ACTION = "change-card";
