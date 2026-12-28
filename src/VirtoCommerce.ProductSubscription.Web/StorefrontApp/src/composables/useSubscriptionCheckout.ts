import { createGlobalState } from "@vueuse/core";
import { computed, ref, shallowRef } from "vue";
import { useCartSubscriptions } from "./useCartSubscriptions";
import type { ISubscriptionCartType } from "./useCartSubscriptions";

/** Why the guard holds the order, as a key under `product_subscriptions.checkout.place_order_hints`. */
export type SubscriptionCheckoutBlockReasonType = "check_failed" | "terms_not_accepted";

/**
 * The subscription terms of the checkout being reviewed, shared by the terms block and the checkout guard. The block
 * sets the cart it reviews; the guard holds the order while that cart's subscriptions load or can't be checked, and when
 * it has any, until the terms are accepted. It blocks nothing else: with no block on the page the server still refuses
 * an order with subscription lines and no consent (`SUBSCRIPTION_TERMS_NOT_ACCEPTED`).
 */
const useSubscriptionCheckoutState = createGlobalState(() => {
  /** The cart the checkout review shows; set by the terms block while it is mounted. */
  const cart = shallowRef<ISubscriptionCartType>();
  /** The terms are accepted for this checkout. */
  const accepted = ref(false);

  const subscriptions = useCartSubscriptions(cart);
  const { loading, failed, hasSubscriptionItems } = subscriptions;

  // A failed check can't tell a subscription line from a one-time one, so the order waits for "Try again".
  const blockReason = computed<SubscriptionCheckoutBlockReasonType | undefined>(() => {
    if (failed.value) {
      return "check_failed";
    }

    return hasSubscriptionItems.value && !accepted.value ? "terms_not_accepted" : undefined;
  });

  const canPlaceOrder = computed(() => !loading.value && !blockReason.value);

  return { cart, accepted, subscriptions, blockReason, canPlaceOrder };
});

export function useSubscriptionCheckout() {
  return useSubscriptionCheckoutState();
}
