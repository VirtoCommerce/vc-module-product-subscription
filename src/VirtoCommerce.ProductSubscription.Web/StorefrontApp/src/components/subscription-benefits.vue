<template>
  <ul class="subscription-benefits">
    <li class="subscription-benefits__item">
      <VcIcon class="subscription-benefits__icon" name="circle-check" size="xs" />

      <span>{{ $t("product_subscriptions.purchase_options.benefit_reminder") }}</span>
    </li>

    <li class="subscription-benefits__item">
      <VcIcon class="subscription-benefits__icon" name="circle-check" size="xs" />

      <span data-test-id="subscription-benefits-actions">
        {{ $t(`product_subscriptions.purchase_options.benefit_actions.${actionsVariant}`) }}
      </span>
    </li>
  </ul>
</template>

<script setup lang="ts">
import { computed } from "vue";
import { skipPauseVariant, useCustomerActions } from "../composables/useCustomerActions";

// Names only the actions the store lets customers take: cancelling is always allowed, skip and pause are store settings.
const { canSkip, canPause } = useCustomerActions();
const actionsVariant = computed(() => skipPauseVariant(canSkip.value, canPause.value));
</script>

<style lang="scss">
.subscription-benefits {
  @apply flex flex-col gap-1 text-xs text-neutral-700;

  &__item {
    @apply flex items-start gap-1.5;
  }

  // On the first line of a wrapped text, in the success colour. The xs icon is as tall as a line of this text, so
  // with no offset the two share the line's centre.
  &__icon {
    --vc-icon-color: var(--color-success-600);

    @apply flex-none;
  }
}
</style>
