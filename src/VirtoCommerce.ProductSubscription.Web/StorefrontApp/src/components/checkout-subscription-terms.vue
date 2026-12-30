<template>
  <VcWidget
    v-if="hasSubscriptionItems || failed"
    :title="$t('product_subscriptions.checkout.title')"
    prepend-icon="refresh"
    size="lg"
    class="checkout-subscription-terms"
    data-test-id="checkout-subscription-terms"
  >
    <VcAlert v-if="failed" color="danger" size="sm" variant="soft" icon>
      {{ $t("product_subscriptions.checkout.items_failed") }}

      <!-- The alert's actions slot gives the button the UI kit look for this alert. -->
      <template #actions>
        <VcButton @click="refresh">
          {{ $t("product_subscriptions.checkout.retry") }}
        </VcButton>
      </template>
    </VcAlert>

    <template v-else>
      <VcAlert
        v-if="showNoPaymentMethod"
        color="warning"
        size="sm"
        variant="soft"
        icon
        class="checkout-subscription-terms__notice"
        data-test-id="checkout-subscription-no-payment-method"
      >
        {{ $t("product_subscriptions.checkout.no_payment_method") }}
      </VcAlert>

      <VcLineItems :items="subscribedLines" with-image class="checkout-subscription-terms__items">
        <template #titles>
          <div class="checkout-subscription-terms__interval-title">
            {{ $t("product_subscriptions.checkout.deliver_every") }}
          </div>
        </template>

        <!-- A configured product: what every delivery brings. Below the line: a narrow card hides its after-title slot. -->
        <template #after-content="{ item }">
          <span
            v-if="compositionOf(item.id)"
            class="checkout-subscription-terms__composition"
            :data-test-id="`checkout-subscription-composition-${item.id}`"
          >
            {{ $t("product_subscriptions.checkout.composition", { items: compositionOf(item.id) }) }}
          </span>
        </template>

        <template #default="{ item }">
          <span class="checkout-subscription-terms__interval">
            <!-- A stacked row (narrow screens) has no column headings: the value carries its own label. -->
            <span class="checkout-subscription-terms__interval-label">
              {{ $t("product_subscriptions.checkout.deliver_every") }}
            </span>

            <span>{{ intervalOf(item.id) }}</span>
          </span>
        </template>
      </VcLineItems>

      <VcAlert
        v-if="termsFailed"
        color="danger"
        size="sm"
        variant="soft"
        icon
        class="checkout-subscription-terms__text"
      >
        {{ $t("product_subscriptions.checkout.terms_failed") }}

        <!-- The alert's actions slot gives the button the UI kit look for this alert. -->
        <template #actions>
          <VcButton @click="loadTerms">
            {{ $t("product_subscriptions.checkout.retry") }}
          </VcButton>
        </template>
      </VcAlert>

      <VcLoader v-else-if="!terms" size="sm" class="checkout-subscription-terms__text" />

      <template v-else>
        <!-- The store changed the terms after they were shown: the text below is the new one, and the box is unticked. -->
        <VcAlert
          v-if="termsChanged"
          color="warning"
          size="sm"
          variant="soft"
          icon
          role="alert"
          class="checkout-subscription-terms__notice"
          data-test-id="checkout-subscription-terms-changed"
        >
          {{ $t("product_subscriptions.checkout.terms_changed") }}
        </VcAlert>

        <!-- The store's terms are Markdown (bold lead-ins, one paragraph per topic); the consent covers exactly this text. -->
        <VcAlert
          color="info"
          size="sm"
          variant="outline"
          icon
          class="checkout-subscription-terms__text"
          data-test-id="checkout-subscription-terms-text"
        >
          <VcMarkdownRender :src="terms.text" />
        </VcAlert>
      </template>

      <!-- The hint is the checkbox's message, so a screen reader reads it with the checkbox (aria-describedby). -->
      <VcCheckbox
        :model-value="accepted"
        :disabled="saving || !terms"
        :message="accepted ? undefined : $t('product_subscriptions.checkout.required')"
        class="checkout-subscription-terms__checkbox"
        test-id="checkout-subscription-terms-checkbox"
        @update:model-value="onToggle"
      >
        {{ $t("product_subscriptions.checkout.agree") }}
      </VcCheckbox>

      <VcAlert v-if="error" color="danger" size="sm" variant="soft" icon class="checkout-subscription-terms__error">{{
        error
      }}</VcAlert>
    </template>
  </VcWidget>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from "vue";
import { useI18n } from "vue-i18n";
import {
  globals,
  Logger,
  prepareLineItem,
  useCardSavingRequirement,
  useCurrentCart,
  useOrderPlacement,
} from "@vc-frontend/core";
import type { CartType, PreparedLineItemType } from "@vc-frontend/core";
import { acceptSubscriptionTerms, getSubscriptionTerms } from "../api/graphql";
import { useSubscriptionCheckout } from "../composables/useSubscriptionCheckout";
import {
  configurationSummary,
  intervalShortLabel,
  needsCardPaymentMethodNotice,
  isTermsChangedRefusal,
  subscriptionErrorMessage,
} from "../utils";
import type { GetSubscriptionTermsQuery } from "../api/graphql/types";

const props = defineProps<{ cart?: CartType }>();

const { t } = useI18n();
const cart = computed(() => props.cart);
// Shared with the checkout guard the module registers at start-up: it reads this cart and the accepted flag.
const checkout = useSubscriptionCheckout();
const { accepted } = checkout;
const { subscribedItems, hasSubscriptionItems, failed, refresh } = checkout.subscriptions;
// The payment list only offers methods that can save a card for a subscription cart; when none can, say why it's empty.
const { availablePaymentMethods } = useCurrentCart();
const showNoPaymentMethod = computed(() =>
  needsCardPaymentMethodNotice(hasSubscriptionItems.value, availablePaymentMethods.value),
);
// Subscriptions are paid with the checkout's card, so accepting the terms makes the card form save it with the consent.
const cardSaving = useCardSavingRequirement();
const { placingOrder } = useOrderPlacement();

const terms = ref<GetSubscriptionTermsQuery["subscriptionTerms"]>();
const termsFailed = ref(false);
/** The store changed the terms after they were shown; the new text is on screen and waits for a consent. */
const termsChanged = ref(false);
const saving = ref(false);
const error = ref<string>();

const subscribedLines = computed<PreparedLineItemType[]>(() => {
  const lines = new Map((cart.value?.items ?? []).map((x) => [x.id, x]));
  return subscribedItems.value.flatMap((x) => {
    const line = lines.get(x.lineItemId);
    return line ? [prepareLineItem(line)] : [];
  });
});

const intervalsByLineId = computed(
  () =>
    new Map(subscribedItems.value.map((x) => [x.lineItemId, intervalShortLabel(t, x.intervalUnit, x.intervalCount)])),
);

const compositionsByLineId = computed(
  () =>
    new Map(
      subscribedLines.value.map((line) => [
        line.id,
        configurationSummary(
          t,
          (line.configurationItems ?? []).map((x) => ({
            productName: x.type === "Product" || x.type === "Variation" ? x.name : undefined,
            customText: x.customText,
            files: x.files,
          })),
        ),
      ]),
    ),
);

function compositionOf(lineItemId: string): string {
  return compositionsByLineId.value.get(lineItemId) ?? "";
}

function intervalOf(lineItemId: string): string {
  return intervalsByLineId.value.get(lineItemId) ?? "";
}

// The terms come in the storefront language. Switching the language reloads the page, so they are loaded again and the
// checkbox starts unticked: a consent always covers the text in the language on screen.
async function loadTerms(): Promise<void> {
  termsFailed.value = false;
  try {
    terms.value = await getSubscriptionTerms();
  } catch (e) {
    Logger.error("checkout-subscription-terms.loadTerms", e);
    termsFailed.value = true;
  }
}

/** Shows the store's new terms in place of the ones the customer read, unticked: a consent covers the text on screen. */
function showChangedTerms(current: NonNullable<typeof terms.value>): void {
  terms.value = current;
  termsChanged.value = true;
  accepted.value = false;
  cardSaving.clear();
}

/** Whether the terms on screen are still the store's; when they aren't, the new ones are shown. */
async function checkTermsUnchanged(): Promise<void> {
  const shown = terms.value;
  if (!shown) {
    return;
  }

  try {
    const current = await getSubscriptionTerms();
    if (current && (current.hash !== shown.hash || current.version !== shown.version)) {
      showChangedTerms(current);
    }
  } catch (e) {
    Logger.error("checkout-subscription-terms.checkTermsUnchanged", e);
  }
}

async function onToggle(value: boolean) {
  error.value = undefined;

  if (!value) {
    accepted.value = false;
    cardSaving.clear();
    return;
  }

  if (!terms.value || !cart.value?.id || !globals.storeId) {
    return;
  }

  saving.value = true;
  try {
    const consentId = await acceptSubscriptionTerms({
      storeId: globals.storeId,
      cartId: cart.value.id,
      termsVersion: terms.value.version,
      termsHash: terms.value.hash,
      // The terms are per language: the server checks the hash against the text in the language the customer read.
      cultureName: globals.cultureName,
    });

    accepted.value = true;
    termsChanged.value = false;
    cardSaving.require(consentId, cart.value.id);
  } catch (e) {
    accepted.value = false;
    if (isTermsChangedRefusal(e)) {
      termsChanged.value = true;
      await loadTerms();
    } else {
      error.value = subscriptionErrorMessage(e, t);
    }
  } finally {
    saving.value = false;
  }
}

// The stored consent lives only as long as this checkbox is ticked. The one exception is an order being placed: placing
// it refetches the cart (no subscribed lines left) and leaves the page, and its payment form still reads the consent.
function withdrawConsent(): void {
  accepted.value = false;
  if (!placingOrder.value) {
    cardSaving.clear();
  }
}

// An order the server refused leaves the shopper on this page. The store may have changed the terms after they were
// accepted (the server refuses the old consent), so the block shows the current ones and asks again when they differ.
watch(placingOrder, (placing, wasPlacing) => {
  if (wasPlacing && !placing && accepted.value) {
    void checkTermsUnchanged();
  }
});

watch(hasSubscriptionItems, (hasItems) => {
  if (!hasItems) {
    withdrawConsent();
  }
});

// The guard reviews the cart this block shows: the order waits until its subscriptions are known, and the terms are
// accepted when there are any.
watch(cart, (value) => (checkout.cart.value = value), { immediate: true });

onMounted(() => {
  // The checkbox starts unticked, so a consent stored earlier (e.g. before going back to the cart) no longer applies.
  accepted.value = false;
  cardSaving.clear();
  void refresh();
  void loadTerms();
});

onUnmounted(() => {
  checkout.cart.value = undefined;
  withdrawConsent();
});
</script>

<style lang="scss">
.checkout-subscription-terms {
  @apply mt-5;

  &__items {
    @apply mb-4;
  }

  &__interval-title {
    @apply whitespace-nowrap text-center;
  }

  // Same breakpoint as the kit's line items: above it a table with headings, below it stacked rows. In the table the
  // kit sizes the column by its cells, so the cell is wide enough for the heading to stay on one line.
  &__composition {
    @apply mt-1 block text-xs text-neutral-600;
  }

  &__interval {
    @apply flex flex-wrap gap-x-1.5 text-sm text-neutral-900;

    @container (width > theme("containers.2xl")) {
      @apply block min-w-28 text-center;
    }
  }

  &__interval-label {
    @apply text-neutral-600;

    @container (width > theme("containers.2xl")) {
      @apply hidden;
    }
  }

  &__text {
    @apply mb-4;
  }

  &__checkbox .vc-input-details__message {
    @apply text-warning-700;
  }

  &__notice {
    @apply mb-3;
  }

  &__error {
    @apply mt-3;
  }
}
</style>
