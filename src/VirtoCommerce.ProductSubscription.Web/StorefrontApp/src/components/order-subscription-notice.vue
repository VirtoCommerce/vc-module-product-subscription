<template>
  <div v-if="paymentFailure || renewal" class="order-subscription-notice">
    <!-- The payment of an order a subscription placed failed: why, whether it is charged again, and what to do. -->
    <VcAlert
      v-if="paymentFailure"
      :color="failureColor"
      variant="soft"
      size="sm"
      icon
      :title="$t('product_subscriptions.payment_failure.title')"
      data-test-id="order-payment-failure"
    >
      <div class="order-subscription-notice__failure">
        <span data-test-id="order-payment-failure-text">{{ failureText }}</span>

        <VcButton
          v-if="paymentFailure.canChangeCard && paymentFailure.subscriptionId"
          size="xs"
          :color="failureColor"
          :to="{
            name: SUBSCRIPTIONS_ROUTE_NAME,
            query: { subscription: paymentFailure.subscriptionId, action: CHANGE_CARD_ACTION },
          }"
          data-test-id="order-payment-failure-change-card"
        >
          {{ $t("product_subscriptions.payment_failure.change_card") }}
        </VcButton>

        <!-- The store doesn't let buyers pick another card: a retry on its own can't fix the failure. -->
        <span v-else-if="!paymentFailure.isRetryScheduled" data-test-id="order-payment-failure-contact-store">
          {{ $t("product_subscriptions.payment_failure.contact_store") }}
        </span>
      </div>
    </VcAlert>

    <!-- On the order details page of an order a subscription placed itself on its delivery date. -->
    <VcAlert v-if="renewal" color="info" variant="soft" size="sm" icon data-test-id="order-subscription-notice">
      <p class="order-subscription-notice__text">
        {{ text }}
        <VcLink
          :to="{ name: SUBSCRIPTIONS_ROUTE_NAME }"
          class="order-subscription-notice__link"
          data-test-id="order-subscription-notice-manage-link"
        >
          {{ $t("product_subscriptions.order.manage") }}
        </VcLink>
      </p>
    </VcAlert>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted } from "vue";
import { useI18n } from "vue-i18n";
import { useOrderSubscriptions } from "../composables/useOrderSubscriptions";
import { paymentFailureColor, useRenewalReasons } from "../composables/useRenewalReasons";
import { CHANGE_CARD_ACTION, SUBSCRIPTIONS_ROUTE_NAME } from "../constants";
import type { CustomerOrderType } from "@vc-frontend/core";

interface IProps {
  order?: CustomerOrderType;
}

const props = defineProps<IProps>();

const { t, d } = useI18n();
const { ensure, renewalFor, subscriptionsOf, paymentFailureFor } = useOrderSubscriptions();
const { paymentFailureText } = useRenewalReasons();

const renewal = renewalFor(() => props.order?.id);
const subscriptions = subscriptionsOf(() => props.order?.id);
const paymentFailure = paymentFailureFor(() => props.order?.id);

const failureColor = computed(() => (paymentFailure.value ? paymentFailureColor(paymentFailure.value) : "danger"));
const failureText = computed(() => (paymentFailure.value ? paymentFailureText(paymentFailure.value) : ""));

/** One text node before the link, so the space in front of it isn't condensed away. */
const text = computed(() => {
  if (!renewal.value) {
    return "";
  }
  const numbers = subscriptions.value.map((x) => x.number);
  const sentences = [t("product_subscriptions.order.automatic", { date: d(renewal.value.scheduledDate, "short") })];
  if (numbers.length) {
    sentences.push(t("product_subscriptions.order.subscriptions", { numbers: numbers.join(", ") }, numbers.length));
  }
  return sentences.join(" ");
});

onMounted(() => {
  if (props.order) {
    void ensure(props.order.id);
  }
});
</script>

<style lang="scss">
.order-subscription-notice {
  @apply flex flex-col gap-3;

  &__failure {
    @apply flex flex-wrap items-center justify-between gap-2;
  }

  &__link {
    @apply text-[--link-color] hover:text-[--link-hover-color];
  }
}
</style>
