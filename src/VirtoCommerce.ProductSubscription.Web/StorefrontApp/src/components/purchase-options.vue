<template>
  <div v-if="offer" class="purchase-options" :class="{ 'purchase-options--compact': compact }">
    <output
      v-if="lineItem && syncState"
      class="purchase-options__status"
      :class="{ 'purchase-options__status--error': syncState === 'error' }"
    >
      <VcIcon :name="syncState === 'error' ? 'exclamation-circle' : 'refresh'" size="xs" />

      <span v-if="syncState === 'error'">{{ syncError }}</span>

      <span v-else-if="activeSubscription">
        {{
          $t("product_subscriptions.purchase_options.in_cart_subscription", {
            interval: intervalLabel($t, activeSubscription.intervalUnit, activeSubscription.intervalCount),
          })
        }}
      </span>

      <span v-else>{{ $t("product_subscriptions.purchase_options.in_cart_once") }}</span>
    </output>

    <!-- A guest can't subscribe: "Add to cart" put a one-time line in the cart. Say so, and how to turn the choice on. -->
    <output v-else-if="isGuestOneTimeLine" class="purchase-options__status purchase-options__status--guest">
      <VcIcon name="info" size="xs" />

      <span>
        {{ $t("product_subscriptions.purchase_options.guest_added_once") }}
        <VcLink :to="signInRoute" data-test-id="purchase-option-guest-sign-in-link">
          {{ $t("product_subscriptions.purchase_options.sign_in") }}
        </VcLink>
      </span>
    </output>

    <!-- A row of a variation list: one checkbox under the row's own add-to-cart, the frequency once it is ticked. -->
    <div v-if="compact" class="purchase-options__compact">
      <VcCheckbox
        :model-value="mode === 'subscribe'"
        size="sm"
        :disabled="isSaving"
        :test-id="`purchase-option-subscribe-${product.id}`"
        @update:model-value="mode = $event ? 'subscribe' : 'once'"
      >
        {{ $t("product_subscriptions.purchase_options.subscribe") }}
      </VcCheckbox>

      <VcSelect
        v-if="mode === 'subscribe'"
        v-model="selectedInterval"
        class="purchase-options__compact-frequency"
        :items="intervalItems"
        text-field="label"
        value-field="key"
        size="xs"
        :aria-label="$t('product_subscriptions.purchase_options.deliver_every')"
        :disabled="isSaving"
        :test-id-dropdown="`purchase-option-frequency-${product.id}`"
      />

      <p v-if="mode === 'subscribe' && !isAuthenticated" class="purchase-options__compact-hint">
        {{ $t("product_subscriptions.purchase_options.sign_in_required") }}
      </p>
    </div>

    <template v-else>
      <fieldset class="purchase-options__choices" :aria-label="$t('product_subscriptions.purchase_options.title')">
        <PurchaseOption
          v-model="mode"
          value="once"
          name="purchase-mode"
          :disabled="isSaving"
          test-id="purchase-option-once"
        >
          <template #title>{{ $t("product_subscriptions.purchase_options.one_time") }}</template>
        </PurchaseOption>

        <PurchaseOption
          v-model="mode"
          value="subscribe"
          name="purchase-mode"
          :disabled="isSaving"
          test-id="purchase-option-subscribe"
        >
          <template #title>{{ $t("product_subscriptions.purchase_options.subscribe") }}</template>

          <SubscriptionFrequencyPicker
            v-model="selectedInterval"
            :intervals="offer.intervals"
            name="purchase-option-frequency"
            :disabled="isSaving"
            test-id="purchase-option-frequency"
          />

          <SubscriptionBenefits class="purchase-options__benefits" />

          <p
            v-if="isConfigurable"
            class="purchase-options__configuration-note"
            data-test-id="purchase-option-configuration-note"
          >
            {{ $t("product_subscriptions.purchase_options.configuration_note") }}
          </p>

          <HowItWorksLink class="purchase-options__how" test-id="purchase-option-how-it-works-link" />

          <VcAlert v-if="!isAuthenticated" color="info" size="sm" variant="soft" icon>
            {{ $t("product_subscriptions.purchase_options.sign_in_required") }}
          </VcAlert>
        </PurchaseOption>
      </fieldset>
    </template>
  </div>
</template>

<script setup lang="ts">
import { computed, ref, toRef, watch } from "vue";
import { useI18n } from "vue-i18n";
import { useRoute } from "vue-router";
import { ROUTES, useConfigurableLineItemId, useNotifications, useShortCart, useUser } from "@vc-frontend/core";
import type { Product } from "@vc-frontend/core";
import { useDefaultCartSubscriptions } from "../composables/useCartSubscriptions";
import {
  useForgetChoicesOutsideCart,
  usePendingSubscriptionChoices,
} from "../composables/usePendingSubscriptionChoices";
import { useSubscriptionOffers } from "../composables/useSubscriptionOffers";
import { subscriptionErrorMessage, intervalKey, intervalLabel, intervalShortLabel, parseIntervalKey } from "../utils";
import HowItWorksLink from "./how-it-works-link.vue";
import PurchaseOption from "./purchase-option.vue";
import SubscriptionBenefits from "./subscription-benefits.vue";
import SubscriptionFrequencyPicker from "./subscription-frequency-picker.vue";

interface IProps {
  product: Product;
  /** A row of a variation list: a checkbox and a frequency list instead of the full choice. */
  compact?: boolean;
}

const props = defineProps<IProps>();
const product = toRef(props, "product");

const { t } = useI18n();
const { isAuthenticated } = useUser();
const { cart, loading: cartLoading } = useShortCart();
const { loadOffers, offerFor } = useSubscriptionOffers();
const { byLineItemId, setSubscription, removeSubscription } = useDefaultCartSubscriptions();
const route = useRoute();
const notifications = useNotifications();
const { choiceFor, remember, forget } = usePendingSubscriptionChoices();
useForgetChoicesOutsideCart(cart);

const offer = computed(() => offerFor(product.value.id));
const mode = ref<"once" | "subscribe">("once");
const selectedInterval = ref<string>();
const syncState = ref<"ok" | "saving" | "error">();
const syncError = ref<string>();
// While a change is saved the choice is locked: a second click would race the first request.
const isSaving = computed(() => syncState.value === "saving");

// No prices or discount badges on the options, for any product (VCST-6861): the block's own price stays the one price
// shown, and a configured product's price there already follows its options.
const isConfigurable = computed(() => !!product.value.isConfigurable);
const { configurableLineItemId } = useConfigurableLineItemId();

const intervalItems = computed(() =>
  (offer.value?.intervals ?? []).map((x) => ({
    key: intervalKey(x.unit, x.count),
    label: intervalShortLabel(t, x.unit, x.count),
  })),
);

// A configured product can be in the cart several times with other options: the line is the one this page edits.
const lineItem = computed(() =>
  isConfigurable.value
    ? cart.value?.items?.find((item) => item.id === configurableLineItemId.value)
    : cart.value?.items?.find((item) => item.productId === product.value.id),
);
const activeSubscription = computed(() => (lineItem.value ? byLineItemId.value.get(lineItem.value.id) : undefined));

watch(
  offer,
  (value) => {
    if (!value) {
      return;
    }

    // A guest back on the page sees the frequency they chose before adding the product.
    const remembered = isAuthenticated.value ? undefined : offerIntervalKey(choiceFor(product.value.id));
    if (remembered) {
      mode.value = "subscribe";
      selectedInterval.value = remembered;
    }

    selectedInterval.value ??= defaultIntervalKey();
  },
  { immediate: true },
);

// Reflect what is already in the cart when the page opens.
watch(
  activeSubscription,
  (value) => {
    if (value && !isSaving.value) {
      mode.value = "subscribe";
      selectedInterval.value = intervalKey(value.intervalUnit, value.intervalCount);
    }
  },
  { immediate: true },
);

// The core adds the line optimistically (random id, empty sku) before the server answers; only the saved line can carry a choice.
function isSavedLine(item: { sku?: string | null } | undefined): boolean {
  return !!item?.sku;
}

const signInRoute = computed(() => ({ name: ROUTES.SIGN_IN.NAME, query: { returnUrl: route.fullPath } }));
const wantsSubscription = computed(() => mode.value === "subscribe" && !!selectedInterval.value);
/** A guest chose Subscribe & Save, and the product is in the cart as a one-time purchase. */
const isGuestOneTimeLine = computed(
  () => !isAuthenticated.value && isSavedLine(lineItem.value) && wantsSubscription.value,
);
// Undefined while the cart is loading, so the line of a cart that just loaded is not taken for one just added. A
// guest with no cart yet has none once the query is done: 0, so the first add (which creates the cart) counts too.
const quantityInCart = computed(() => {
  if (!cart.value) {
    return cartLoading?.value === false ? 0 : undefined;
  }
  return isSavedLine(lineItem.value) ? (lineItem.value?.quantity ?? 0) : 0;
});

const GUEST_NOTIFICATION_GROUP = "product-subscription-guest-added";

/** Keeps a guest's choice for the cart to offer after sign-in, or drops it when they go back to a one-time purchase. */
function keepGuestChoice(): void {
  if (wantsSubscription.value) {
    remember(product.value.id, selectedInterval.value!);
  } else {
    forget(product.value.id);
  }
}

// A guest who chose Subscribe & Save and added the product: it is a one-time line, and they are told why.
watch(quantityInCart, (quantity, previous) => {
  if (isAuthenticated.value || !wantsSubscription.value || quantity === undefined || previous === undefined) {
    return;
  }
  if (quantity <= previous) {
    return;
  }

  keepGuestChoice();
  notifications.warning({
    text: t("product_subscriptions.purchase_options.guest_added_once"),
    group: GUEST_NOTIFICATION_GROUP,
    singleInGroup: true,
    button: { text: t("product_subscriptions.purchase_options.sign_in"), to: signInRoute.value },
  });
});

// A guest who changes the choice of a product already in the cart: the kept choice follows.
watch([mode, selectedInterval], () => {
  if (!isAuthenticated.value && isSavedLine(lineItem.value)) {
    keepGuestChoice();
  }
});

async function syncCartLine(): Promise<void> {
  if (!offer.value || !lineItem.value || !isSavedLine(lineItem.value) || !isAuthenticated.value) {
    return;
  }

  const current = activeSubscription.value;

  try {
    if (wantsSubscription.value) {
      const { unit, count } = parseIntervalKey(selectedInterval.value!);
      if (current?.intervalUnit === unit && current.intervalCount === count) {
        syncState.value = "ok";
        return;
      }

      syncState.value = "saving";
      await setSubscription(lineItem.value.id, offer.value.planId, unit, count);
    } else if (current) {
      syncState.value = "saving";
      await removeSubscription(lineItem.value.id);
    }

    syncState.value = "ok";
    syncError.value = undefined;
  } catch (e) {
    syncState.value = "error";
    syncError.value = subscriptionErrorMessage(e, t);
  }
}

// The core add-to-cart creates the line; the choice is applied to it as soon as it exists or changes.
watch([() => lineItem.value?.id, mode, selectedInterval], () => void syncCartLine());

/** The key, if the offer still has that frequency. */
function offerIntervalKey(key: string | undefined): string | undefined {
  return key && offer.value?.intervals.some((x) => intervalKey(x.unit, x.count) === key) ? key : undefined;
}

/** The offer's default frequency (its first when none is marked). */
function defaultIntervalKey(): string | undefined {
  const intervals = offer.value?.intervals ?? [];
  const interval = intervals.find((x) => x.isDefault) ?? intervals[0];
  return interval ? intervalKey(interval.unit, interval.count) : undefined;
}

void loadOffers([product.value.id]);
</script>

<style lang="scss">
.purchase-options {
  @apply mt-3 flex flex-col gap-3;

  &__choices {
    @apply flex flex-col gap-2;
  }

  &--compact {
    @apply mt-2 gap-2;
  }

  &__compact {
    @apply flex flex-wrap items-center gap-x-3 gap-y-1.5;
  }

  &__compact-frequency {
    @apply w-36;
  }

  &__compact-hint {
    @apply basis-full text-xs text-neutral-600;
  }

  &__configuration-note {
    @apply text-xs text-neutral-600;
  }

  &__status {
    @apply flex items-center gap-1.5 text-xs text-success-700;

    &--error {
      @apply text-danger;
    }

    &--guest {
      @apply items-start text-warning-700;
    }
  }
}
</style>
