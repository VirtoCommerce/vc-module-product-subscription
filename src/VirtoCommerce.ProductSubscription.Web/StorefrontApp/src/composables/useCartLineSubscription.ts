import { computed, toValue } from "vue";
import { useI18n } from "vue-i18n";
import { useCurrentCart, useModal, useUser } from "@vc-frontend/core";
import type { PreparedLineItemType } from "@vc-frontend/core";
import PurchaseOptionsModal from "../components/purchase-options-modal.vue";
import { firstRenewalDate, intervalKey, intervalLabel, parseIntervalKey } from "../utils";
import { useCurrentCartSubscriptions } from "./useCartSubscriptions";
import { usePendingSubscriptionChoices } from "./usePendingSubscriptionChoices";
import { useSubscriptionOffers } from "./useSubscriptionOffers";
import type { MaybeRefOrGetter } from "vue";

/** A cart line's subscription: its offer, the chosen frequency, and the "Purchase options" dialog that changes it. */
export function useCartLineSubscription(lineItemSource: MaybeRefOrGetter<PreparedLineItemType>) {
  const { t } = useI18n();
  const { openModal } = useModal();
  const { refetch: refetchCart } = useCurrentCart();
  const { offerFor } = useSubscriptionOffers();
  const { byLineItemId, setSubscription, removeSubscription } = useCurrentCartSubscriptions();
  const { isAuthenticated } = useUser();
  const { choiceFor, forget } = usePendingSubscriptionChoices();

  const lineItem = computed(() => toValue(lineItemSource));
  const offer = computed(() => offerFor(lineItem.value.productId));
  const subscription = computed(() => byLineItemId.value.get(lineItem.value.id));
  const currentKey = computed(() =>
    subscription.value ? intervalKey(subscription.value.intervalUnit, subscription.value.intervalCount) : undefined,
  );
  const currentLabel = computed(() =>
    subscription.value ? intervalLabel(t, subscription.value.intervalUnit, subscription.value.intervalCount) : "",
  );
  /** Counted from today: the first delivery is the order itself. */
  const nextDelivery = computed(() => {
    if (!subscription.value) {
      return undefined;
    }
    const { planId, intervalUnit, intervalCount } = subscription.value;
    // The offer can be of another plan, when the plans changed after the line was subscribed.
    const commonDate = offer.value?.planId === planId ? offer.value?.commonRenewalDate : undefined;
    return firstRenewalDate(new Date(), intervalUnit, intervalCount, commonDate);
  });

  /**
   * The frequency chosen as a guest on the product page, before the product went in the cart as a one-time purchase:
   * only while the line is not subscribed and the offer still has that frequency.
   */
  const pendingKey = computed(() => {
    const key = choiceFor(lineItem.value.productId);
    const offered = offer.value?.intervals.some((x) => intervalKey(x.unit, x.count) === key);
    return key && offered && !subscription.value ? key : undefined;
  });
  const pendingLabel = computed(() => {
    if (!pendingKey.value) {
      return "";
    }
    const { unit, count } = parseIntervalKey(pendingKey.value);
    return intervalLabel(t, unit, count);
  });

  async function save(key: string | undefined): Promise<void> {
    const planId = offer.value?.planId;
    if (!planId || key === currentKey.value) {
      return;
    }

    if (key) {
      const { unit, count } = parseIntervalKey(key);
      await setSubscription(lineItem.value.id, planId, unit, count);
      // The guest's choice is used: the line now has a subscription of its own.
      dismissPendingChoice();
    } else {
      await removeSubscription(lineItem.value.id);
    }

    await refetchCart();
  }

  /** Subscribes the line with the frequency chosen as a guest. Signed-in only: a guest can't subscribe. */
  async function subscribeWithPendingChoice(): Promise<void> {
    if (isAuthenticated.value && pendingKey.value) {
      await save(pendingKey.value);
    }
  }

  function dismissPendingChoice(): void {
    if (lineItem.value.productId) {
      forget(lineItem.value.productId);
    }
  }

  function openPurchaseOptions(triggerElement?: HTMLElement): void {
    if (!offer.value) {
      return;
    }

    openModal({
      component: PurchaseOptionsModal,
      props: {
        productName: lineItem.value.name,
        offer: offer.value,
        currentKey: currentKey.value,
        suggestedKey: pendingKey.value,
        onSave: save,
      },
      triggerElement,
    });
  }

  return {
    offer,
    subscription,
    currentLabel,
    nextDelivery,
    pendingKey,
    pendingLabel,
    openPurchaseOptions,
    subscribeWithPendingChoice,
    dismissPendingChoice,
  };
}
