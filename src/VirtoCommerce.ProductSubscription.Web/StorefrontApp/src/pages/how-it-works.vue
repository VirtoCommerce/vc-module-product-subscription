<template>
  <VcContainer class="how-it-works">
    <div class="how-it-works__content">
      <VcTypography tag="h1">{{ $t("product_subscriptions.how_it_works.title") }}</VcTypography>

      <VcTypography>{{ $t("product_subscriptions.how_it_works.lead") }}</VcTypography>

      <VcWidget :title="$t('product_subscriptions.how_it_works.steps.title')" prepend-icon="refresh-cw" size="lg">
        <ol class="how-it-works__steps">
          <li v-for="step in STEPS" :key="step.key" class="how-it-works__step">
            <VcShape class="how-it-works__step-icon" :icon="step.icon" />

            <div class="how-it-works__step-text">
              <VcTypography tag="h2" variant="h6">
                {{ $t(`product_subscriptions.how_it_works.steps.${step.key}.title`) }}
              </VcTypography>

              <p>{{ $t(`product_subscriptions.how_it_works.steps.${step.key}.text`) }}</p>
            </div>
          </li>
        </ol>
      </VcWidget>

      <div class="how-it-works__rules">
        <VcWidget
          v-for="rule in RULES"
          :key="rule.key"
          :title="$t(`product_subscriptions.how_it_works.rules.${rule.key}.title`)"
          :prepend-icon="rule.icon"
        >
          <VcList>
            <VcListItem
              v-for="index in rule.items"
              :key="index"
              :description="$t(`product_subscriptions.how_it_works.rules.${rule.key}.items.${index - 1}`)"
            />
          </VcList>
        </VcWidget>
      </div>

      <VcWidget :title="$t('product_subscriptions.how_it_works.manage.title')" prepend-icon="settings">
        <div class="how-it-works__manage">
          <VcTypography>{{ $t("product_subscriptions.how_it_works.manage.text") }}</VcTypography>

          <VcButton
            :to="{ name: SUBSCRIPTIONS_ROUTE_NAME }"
            variant="outline"
            size="sm"
            data-test-id="how-it-works-subscriptions-button"
          >
            {{ $t("product_subscriptions.how_it_works.manage.button") }}
          </VcButton>
        </div>
      </VcWidget>
    </div>
  </VcContainer>
</template>

<script setup lang="ts">
import { computed } from "vue";
import { useI18n } from "vue-i18n";
import { usePageHead } from "@vc-frontend/core";
import { SUBSCRIPTIONS_ROUTE_NAME } from "../constants";

type StepKeyType = "choose" | "remind" | "deliver";
type RuleKeyType = "savings" | "prices" | "changes" | "payment" | "cancel" | "availability";

const STEPS: { key: StepKeyType; icon: string }[] = [
  { key: "choose", icon: "repeat" },
  { key: "remind", icon: "mail" },
  { key: "deliver", icon: "truck" },
];

/** `items` is the number of entries in the rule's `items` array in the locale files. */
const RULES: { key: RuleKeyType; icon: string; items: number }[] = [
  { key: "savings", icon: "badge-percent", items: 3 },
  { key: "prices", icon: "tag", items: 3 },
  { key: "changes", icon: "calendar-clock", items: 3 },
  { key: "payment", icon: "credit-card", items: 3 },
  { key: "cancel", icon: "circle-x", items: 3 },
  { key: "availability", icon: "package", items: 2 },
];

const { t } = useI18n();

usePageHead({ title: computed(() => t("product_subscriptions.how_it_works.title")) });
</script>

<style lang="scss">
.how-it-works {
  &__content {
    @apply flex flex-col gap-5;
  }

  &__steps {
    @apply grid gap-5;

    @media (width >= theme("screens.md")) {
      @apply grid-cols-3;
    }
  }

  &__step {
    @apply flex items-start gap-3;
  }

  &__step-icon {
    @apply shrink-0;
  }

  // The step's text in the list items' size (VcListItem's description), so the page has one body size in its widgets.
  &__step-text {
    @apply flex flex-col gap-1 text-sm;
  }

  &__rules {
    @apply grid gap-5;

    @media (width >= theme("screens.md")) {
      @apply grid-cols-2;
    }

    @media (width >= theme("screens.xl")) {
      @apply grid-cols-3;
    }
  }

  &__manage {
    @apply flex flex-wrap items-center justify-between gap-3;
  }
}
</style>
