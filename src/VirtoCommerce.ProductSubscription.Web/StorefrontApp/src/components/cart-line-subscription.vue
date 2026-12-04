<template>
  <div
    v-if="offer && subscription"
    class="cart-line-subscription"
    :class="{ 'cart-line-subscription--configured': lineItem.isConfigurable }"
  >
    <SubscriptionSummary
      class="cart-line-subscription__summary"
      :label="currentLabel"
      :changeable="!readonly"
      :change-test-id="`cart-line-subscription-change-${lineItem.id}`"
      @change="openPurchaseOptions()"
    />

    <VcAlert v-if="nextDelivery" color="info" size="sm" variant="soft" icon>
      {{ $t("product_subscriptions.cart.subscribed_hint", { date: $d(nextDelivery, "short") }) }}
    </VcAlert>
  </div>

  <!-- Subscribe & Save chosen as a guest: the line went in the cart as a one-time purchase. -->
  <div
    v-else-if="offer && pendingKey"
    class="cart-line-subscription"
    :class="{ 'cart-line-subscription--configured': lineItem.isConfigurable }"
  >
    <VcAlert
      v-if="isAuthenticated"
      color="info"
      size="sm"
      variant="soft"
      icon
      :data-test-id="`cart-line-pending-subscription-${lineItem.id}`"
    >
      <p>{{ $t("product_subscriptions.cart.pending_choice", { interval: pendingLabel }) }}</p>

      <!-- Read-only while the cart updates, and on checkout's review: the choice is shown, not acted on. -->
      <div v-if="!readonly" class="cart-line-subscription__actions">
        <VcButton
          size="xs"
          color="secondary"
          variant="soft"
          prepend-icon="refresh-cw"
          :loading="saving"
          :data-test-id="`cart-line-pending-subscribe-${lineItem.id}`"
          @click="subscribe"
        >
          {{ $t("product_subscriptions.cart.pending_subscribe", { interval: pendingLabel }) }}
        </VcButton>

        <VcButton
          size="xs"
          color="secondary"
          variant="ghost"
          :disabled="saving"
          :data-test-id="`cart-line-pending-dismiss-${lineItem.id}`"
          @click="dismissPendingChoice()"
        >
          {{ $t("product_subscriptions.cart.pending_dismiss") }}
        </VcButton>
      </div>

      <p v-if="error" class="cart-line-subscription__error" role="alert">{{ error }}</p>
    </VcAlert>

    <VcAlert
      v-else
      color="warning"
      size="sm"
      variant="soft"
      icon
      :data-test-id="`cart-line-guest-subscription-${lineItem.id}`"
    >
      {{ $t("product_subscriptions.purchase_options.guest_added_once") }}
      <VcLink :to="signInRoute" :data-test-id="`cart-line-guest-sign-in-${lineItem.id}`">
        {{ $t("product_subscriptions.purchase_options.sign_in") }}
      </VcLink>
    </VcAlert>
  </div>
</template>

<script setup lang="ts">
import { computed, ref, toRef } from "vue";
import { useI18n } from "vue-i18n";
import { useRoute } from "vue-router";
import { ROUTES, useShortCart, useUser } from "@vc-frontend/core";
import { useCartLineSubscription } from "../composables/useCartLineSubscription";
import { useForgetChoicesOutsideCart } from "../composables/usePendingSubscriptionChoices";
import { subscriptionErrorMessage } from "../utils";
import SubscriptionSummary from "./subscription-summary.vue";
import type { PreparedLineItemType } from "@vc-frontend/core";

interface IProps {
  lineItem: PreparedLineItemType;
  readonly?: boolean;
}

const props = defineProps<IProps>();

const { t } = useI18n();
const route = useRoute();
const { isAuthenticated } = useUser();
const { cart: defaultCart } = useShortCart();
const {
  offer,
  subscription,
  currentLabel,
  nextDelivery,
  pendingKey,
  pendingLabel,
  openPurchaseOptions,
  subscribeWithPendingChoice,
  dismissPendingChoice,
} = useCartLineSubscription(toRef(props, "lineItem"));

// A product removed from the cart (or ordered) takes the guest's choice with it.
useForgetChoicesOutsideCart(defaultCart);

const signInRoute = computed(() => ({ name: ROUTES.SIGN_IN.NAME, query: { returnUrl: route.fullPath } }));
const saving = ref(false);
const error = ref<string>();

async function subscribe(): Promise<void> {
  saving.value = true;
  error.value = undefined;
  try {
    await subscribeWithPendingChoice();
  } catch (e) {
    error.value = subscriptionErrorMessage(e, t);
  } finally {
    saving.value = false;
  }
}
</script>

<style lang="scss">
.cart-line-subscription {
  @apply mt-3 flex flex-col gap-2;

  // The cart's components list follows right below: keep them apart.
  &--configured {
    @apply mb-3;
  }

  &__actions {
    @apply mt-2 flex flex-wrap items-center gap-2;
  }

  &__error {
    @apply mt-2 text-danger;
  }
}
</style>
