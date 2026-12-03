<template>
  <!-- In Order history: the order was placed by a subscription on its delivery date, not by the customer. -->
  <VcBadge
    v-if="renewal"
    class="order-subscription-badge"
    color="info"
    variant="soft"
    size="sm"
    rounded
    nowrap
    :title="$t('product_subscriptions.order.automatic', { date: $d(new Date(renewal.scheduledDate)) })"
    :data-test-id="`order-subscription-badge-${order.id}`"
  >
    {{ $t("product_subscriptions.order.badge") }}
  </VcBadge>

  <!-- The payment of a subscription order failed; the order page tells why and what to do. -->
  <VcBadge
    v-if="paymentFailure"
    class="order-subscription-badge"
    :color="paymentFailureColor(paymentFailure)"
    variant="soft"
    size="sm"
    rounded
    nowrap
    :title="paymentFailureText(paymentFailure)"
    :data-test-id="`order-payment-failure-badge-${order.id}`"
  >
    {{ $t("product_subscriptions.payment_failure.badge") }}
  </VcBadge>
</template>

<script setup lang="ts">
import { onMounted } from "vue";
import { useOrderSubscriptions } from "../composables/useOrderSubscriptions";
import { paymentFailureColor, useRenewalReasons } from "../composables/useRenewalReasons";
import type { CustomerOrderType } from "@vc-frontend/core";

interface IProps {
  order: CustomerOrderType;
}

const props = defineProps<IProps>();

const { ensure, renewalFor, paymentFailureFor } = useOrderSubscriptions();
const { paymentFailureText } = useRenewalReasons();

const renewal = renewalFor(() => props.order.id);
const paymentFailure = paymentFailureFor(() => props.order.id);

onMounted(() => {
  void ensure(props.order.id);
});
</script>
