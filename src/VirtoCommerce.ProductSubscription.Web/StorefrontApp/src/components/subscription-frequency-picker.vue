<template>
  <div
    class="subscription-frequency-picker"
    :class="{ 'subscription-frequency-picker--disabled': disabled }"
    :inert="disabled || undefined"
  >
    <VcLabel size="xs">
      {{ $t("product_subscriptions.purchase_options.deliver_every") }}
    </VcLabel>

    <VcVariantPickerGroup
      :model-value="model"
      type="card"
      size="sm"
      :columns="2"
      :name="name"
      :aria-label="$t('product_subscriptions.purchase_options.deliver_every')"
      :test-id="testId"
      @update:model-value="select"
    >
      <VcVariantPicker
        v-for="option in options"
        :key="option.key"
        type="card"
        size="sm"
        :value="option.key"
        is-available
        :test-id="`${testId}-${option.key}`"
      >
        <span class="subscription-frequency-picker__label">{{ option.label }}</span>
      </VcVariantPicker>
    </VcVariantPickerGroup>
  </div>
</template>

<script setup lang="ts">
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { intervalKey, intervalShortLabel } from "../utils";
import type { SubscriptionIntervalUnit } from "../api/graphql/types";

interface IProps {
  intervals: { unit: SubscriptionIntervalUnit; count: number }[];
  name: string;
  disabled?: boolean;
  testId?: string;
}

const props = defineProps<IProps>();
/** The selected interval key (`MONTH:1`). */
const model = defineModel<string>();

const { t } = useI18n();

const options = computed(() =>
  props.intervals.map((x) => ({ key: intervalKey(x.unit, x.count), label: intervalShortLabel(t, x.unit, x.count) })),
);
function select(key: string | string[] | undefined): void {
  if (typeof key === "string") {
    model.value = key;
  }
}
</script>

<style lang="scss">
.subscription-frequency-picker {
  @apply flex flex-col gap-2;

  // The picker has no disabled state; while a change is saved the whole choice is inert.
  &--disabled {
    @apply opacity-60;
  }

  // Keeps the look of the former text tile: a card's content is start-aligned and inherits the black weight.
  &__label {
    @apply block text-center font-bold;
  }
}
</style>
