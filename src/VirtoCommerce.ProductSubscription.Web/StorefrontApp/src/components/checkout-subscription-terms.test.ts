import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useSubscriptionCheckout } from "../composables/useSubscriptionCheckout";
import CheckoutSubscriptionTerms from "./checkout-subscription-terms.vue";
import type { CartType } from "@vc-frontend/core";
import type { MaybeRefOrGetter } from "vue";

const h = vi.hoisted(() => ({
  acceptSubscriptionTerms: vi.fn(),
  getSubscriptionTerms: vi.fn(),
  refresh: vi.fn(),
}));

const state = vi.hoisted(() => ({
  /** What the card-saving capability holds: the consent a card form saves the card with. */
  cardSaving: undefined as { consentId?: string; cartId: string } | undefined,
  placingOrder: undefined as unknown as { value: boolean },
  subscribedItems: undefined as unknown as { value: { lineItemId: string }[] },
  loading: undefined as unknown as { value: boolean },
  failed: undefined as unknown as { value: boolean },
}));

vi.mock("vue-i18n", () => ({
  useI18n: () => ({ t: (key: string) => key }),
}));

vi.mock("@vc-frontend/core", async (importOriginal) => {
  const { ref } = await import("vue");
  state.placingOrder = ref(false);
  return {
    ...(await importOriginal<Record<string, unknown>>()),
    globals: { storeId: "store-1", cultureName: "pt-BR" },
    Logger: { error: vi.fn(), warn: vi.fn() },
    prepareLineItem: (item: { id: string; name: string }) => ({ id: item.id, name: item.name }),
    useCurrentCart: () => ({ availablePaymentMethods: ref([{ code: "card" }]) }),
    useOrderPlacement: () => ({ placingOrder: state.placingOrder }),
    useCardSavingRequirement: () => ({
      require: (consentId: string | undefined, cartId: string) => {
        state.cardSaving = { consentId, cartId };
      },
      clear: () => {
        state.cardSaving = undefined;
      },
    }),
  };
});

vi.mock("../api/graphql", () => ({
  acceptSubscriptionTerms: h.acceptSubscriptionTerms,
  getSubscriptionTerms: h.getSubscriptionTerms,
}));

vi.mock("../composables/useCartSubscriptions", async () => {
  const { computed, ref, toValue } = await import("vue");
  state.subscribedItems = ref([]);
  state.loading = ref(false);
  state.failed = ref(false);
  return {
    useCartSubscriptions: (cartSource: MaybeRefOrGetter<{ id?: string } | undefined>) => ({
      subscribedItems: state.subscribedItems,
      hasSubscriptionItems: computed(() => !!toValue(cartSource)?.id && state.subscribedItems.value.length > 0),
      loading: state.loading,
      failed: state.failed,
      refresh: h.refresh,
    }),
  };
});

// A block left mounted would still watch the shared checkout state of the next test.
enableAutoUnmount(afterEach);

const cart = { id: "cart-1", items: [{ id: "line-1", name: "Coffee" }] } as unknown as CartType;
const cartWithoutSubscribedLine = { id: "cart-1", items: [{ id: "line-2", name: "Mug" }] } as unknown as CartType;

function mountTerms() {
  return mount(CheckoutSubscriptionTerms, {
    props: { cart },
    global: {
      stubs: {
        VcWidget: { template: "<div><slot /></div>" },
        VcAlert: { template: "<div><slot /><slot name='actions' /></div>" },
        VcButton: true,
        VcLoader: true,
        VcLineItems: true,
        VcMarkdownRender: true,
        VcCheckbox: { name: "VcCheckbox", props: ["modelValue", "message"], template: "<input type='checkbox' />" },
      },
      mocks: { $t: (key: string) => key },
    },
  });
}

async function tickTerms(wrapper: ReturnType<typeof mountTerms>) {
  wrapper.findComponent({ name: "VcCheckbox" }).vm.$emit("update:model-value", true);
  await flushPromises();
}

function storedRequirement() {
  return state.cardSaving;
}

describe("CheckoutSubscriptionTerms: stored card-saving consent", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    state.cardSaving = undefined;
    state.placingOrder.value = false;
    state.subscribedItems.value = [{ lineItemId: "line-1" }];
    h.getSubscriptionTerms.mockResolvedValue({ text: "Terms", version: "1", hash: "hash" });
    h.acceptSubscriptionTerms.mockResolvedValue("consent-1");
  });

  it("stores the consent when the terms are ticked", async () => {
    const wrapper = mountTerms();
    await flushPromises();

    await tickTerms(wrapper);

    expect(storedRequirement()).toMatchObject({ consentId: "consent-1", cartId: "cart-1" });
  });

  // VCST-6995: the terms are per language; the consent is checked against the text in the language on screen.
  it("accepts the terms in the storefront language they were shown in", async () => {
    h.getSubscriptionTerms.mockResolvedValue({ text: "Termos", version: "1", hash: "hash-pt-BR" });
    const wrapper = mountTerms();
    await flushPromises();

    await tickTerms(wrapper);

    expect(h.acceptSubscriptionTerms).toHaveBeenCalledWith({
      storeId: "store-1",
      cartId: "cart-1",
      termsVersion: "1",
      termsHash: "hash-pt-BR",
      cultureName: "pt-BR",
    });
  });

  it("clears a consent stored earlier when the block mounts with the box unticked", async () => {
    state.cardSaving = { consentId: "old", cartId: "cart-1" };

    mountTerms();
    await flushPromises();

    expect(storedRequirement()).toBeUndefined();
  });

  it("clears the consent when the subscribed line leaves the cart and other lines stay", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    await wrapper.setProps({ cart: cartWithoutSubscribedLine });
    state.subscribedItems.value = [];
    await flushPromises();

    expect(storedRequirement()).toBeUndefined();
  });

  it("clears the consent when the subscribed line is turned one-time", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    state.subscribedItems.value = [];
    await flushPromises();

    expect(storedRequirement()).toBeUndefined();
  });

  it("clears the consent when the block is dropped, e.g. the cart was left empty", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    wrapper.unmount();

    expect(storedRequirement()).toBeUndefined();
  });

  it("asks again after going back to the cart and turning the subscription off (multi-step)", async () => {
    const review = mountTerms();
    await flushPromises();
    await tickTerms(review);

    // Back to the cart: the review page and its block go away, and the subscription is turned off there.
    review.unmount();
    state.subscribedItems.value = [];

    // Back to the review: nothing to consent to, and nothing stored.
    const again = mountTerms();
    await flushPromises();

    expect(storedRequirement()).toBeUndefined();
    expect(again.findComponent({ name: "VcCheckbox" }).exists()).toBe(false);
  });

  it("keeps the consent while an order is placed, so the order's payment step still reads it", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    // Placing the order refetches the cart (no subscribed lines left) and then leaves the review page.
    state.placingOrder.value = true;
    state.subscribedItems.value = [];
    await flushPromises();
    wrapper.unmount();

    expect(storedRequirement()).toMatchObject({ consentId: "consent-1", cartId: "cart-1" });
  });

  it("clears the consent when the box is unticked", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    wrapper.findComponent({ name: "VcCheckbox" }).vm.$emit("update:model-value", false);
    await flushPromises();

    expect(storedRequirement()).toBeUndefined();
  });
});

// The module registers the checkout guard at start-up; the block only tells it which cart it reviews and whether the
// terms are accepted.
describe("CheckoutSubscriptionTerms: checkout guard state", () => {
  const checkout = useSubscriptionCheckout();

  beforeEach(() => {
    vi.clearAllMocks();
    state.cardSaving = undefined;
    state.placingOrder.value = false;
    state.loading.value = false;
    state.failed.value = false;
    checkout.cart.value = undefined;
    checkout.accepted.value = false;
    state.subscribedItems.value = [{ lineItemId: "line-1" }];
    h.getSubscriptionTerms.mockResolvedValue({ text: "Terms", version: "1", hash: "hash" });
    h.acceptSubscriptionTerms.mockResolvedValue("consent-1");
  });

  it("holds a subscription cart until the terms are accepted, and nothing when no cart is reviewed", async () => {
    expect(checkout.canPlaceOrder.value).toBe(true);

    const wrapper = mountTerms();
    await flushPromises();
    expect(checkout.cart.value?.id).toBe("cart-1");
    expect(checkout.canPlaceOrder.value).toBe(false);

    await tickTerms(wrapper);
    expect(checkout.canPlaceOrder.value).toBe(true);

    wrapper.unmount();
    expect(checkout.cart.value).toBeUndefined();
    expect(checkout.accepted.value).toBe(false);
    expect(checkout.canPlaceOrder.value).toBe(true);
  });

  it("holds the order while the cart's subscriptions load", async () => {
    state.loading.value = true;
    state.subscribedItems.value = [];

    const wrapper = mountTerms();
    await flushPromises();

    expect(checkout.canPlaceOrder.value).toBe(false);
    wrapper.unmount();
  });

  // VCST-6863: a failed check can't tell a subscription line from a one-time one, so the order waits for "Try again".
  it("holds the order while the cart's subscriptions can't be checked, and lets it through once they are", async () => {
    state.failed.value = true;
    state.subscribedItems.value = [];

    const wrapper = mountTerms();
    await flushPromises();

    expect(checkout.canPlaceOrder.value).toBe(false);
    expect(checkout.blockReason.value).toBe("check_failed");

    state.failed.value = false;
    expect(checkout.canPlaceOrder.value).toBe(true);
    expect(checkout.blockReason.value).toBeUndefined();
    wrapper.unmount();
  });

  it("says the terms are not accepted while they hold the order", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    expect(checkout.blockReason.value).toBe("terms_not_accepted");

    await tickTerms(wrapper);
    expect(checkout.blockReason.value).toBeUndefined();
    wrapper.unmount();
  });

  it("lets the order through without terms when the cart has no subscriptions", async () => {
    state.subscribedItems.value = [];

    const wrapper = mountTerms();
    await flushPromises();

    expect(checkout.canPlaceOrder.value).toBe(true);
    wrapper.unmount();
  });
});

// VCST-6863: the store changed the terms after the customer read them. The consent covers the text on screen, so the
// block shows the new text, unticked, says why, and accepting it works without reloading the page.
describe("CheckoutSubscriptionTerms: terms changed during checkout", () => {
  const oldTerms = { text: "Old terms", version: "1", hash: "hash-old" };
  const newTerms = { text: "New terms", version: "2", hash: "hash-new" };
  const termsChangedError = {
    graphQLErrors: [{ extensions: { code: "SUBSCRIPTION_ERROR", data: { reason: "TERMS_CHANGED" } } }],
  };

  beforeEach(() => {
    vi.clearAllMocks();
    state.cardSaving = undefined;
    state.placingOrder.value = false;
    state.loading.value = false;
    state.failed.value = false;
    state.subscribedItems.value = [{ lineItemId: "line-1" }];
    h.getSubscriptionTerms.mockResolvedValue(oldTerms);
    h.acceptSubscriptionTerms.mockResolvedValue("consent-1");
  });

  function shownTermsText(wrapper: ReturnType<typeof mountTerms>) {
    return wrapper.findComponent({ name: "VcMarkdownRender" }).attributes("src");
  }

  it("shows the new terms when the consent is refused for old ones, and accepts the new ones", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    h.getSubscriptionTerms.mockResolvedValue(newTerms);
    h.acceptSubscriptionTerms.mockRejectedValueOnce(termsChangedError);

    await tickTerms(wrapper);

    expect(shownTermsText(wrapper)).toBe("New terms");
    expect(wrapper.find("[data-test-id='checkout-subscription-terms-changed']").exists()).toBe(true);
    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("modelValue")).toBe(false);
    expect(wrapper.text()).not.toContain("product_subscriptions.errors.generic");

    await tickTerms(wrapper);

    expect(h.acceptSubscriptionTerms).toHaveBeenLastCalledWith(
      expect.objectContaining({ termsVersion: "2", termsHash: "hash-new" }),
    );
    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("modelValue")).toBe(true);
    expect(wrapper.find("[data-test-id='checkout-subscription-terms-changed']").exists()).toBe(false);
    expect(storedRequirement()).toMatchObject({ consentId: "consent-1", cartId: "cart-1" });
  });

  it("shows the new terms, unticked, when the order is refused after the store changed them", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    // The order is refused (SUBSCRIPTION_TERMS_CHANGED): placing it ends and the shopper stays on the page.
    h.getSubscriptionTerms.mockResolvedValue(newTerms);
    state.placingOrder.value = true;
    await flushPromises();
    state.placingOrder.value = false;
    await flushPromises();

    expect(shownTermsText(wrapper)).toBe("New terms");
    expect(wrapper.find("[data-test-id='checkout-subscription-terms-changed']").exists()).toBe(true);
    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("modelValue")).toBe(false);
    expect(storedRequirement()).toBeUndefined();
    expect(useSubscriptionCheckout().canPlaceOrder.value).toBe(false);
  });

  it("keeps the consent when an order is refused for another reason", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    await tickTerms(wrapper);

    state.placingOrder.value = true;
    await flushPromises();
    state.placingOrder.value = false;
    await flushPromises();

    expect(shownTermsText(wrapper)).toBe("Old terms");
    expect(wrapper.find("[data-test-id='checkout-subscription-terms-changed']").exists()).toBe(false);
    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("modelValue")).toBe(true);
    expect(storedRequirement()).toMatchObject({ consentId: "consent-1" });
  });
});

// VCST-6863: the hint is the checkbox's own message, so a screen reader reads it with the checkbox (aria-describedby).
describe("CheckoutSubscriptionTerms: consent hint", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    state.placingOrder.value = false;
    state.loading.value = false;
    state.failed.value = false;
    state.subscribedItems.value = [{ lineItemId: "line-1" }];
    h.getSubscriptionTerms.mockResolvedValue({ text: "Terms", version: "1", hash: "hash" });
    h.acceptSubscriptionTerms.mockResolvedValue("consent-1");
  });

  it("gives the checkbox the hint until the terms are accepted", async () => {
    const wrapper = mountTerms();
    await flushPromises();
    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("message")).toBe(
      "product_subscriptions.checkout.required",
    );

    await tickTerms(wrapper);

    expect(wrapper.findComponent({ name: "VcCheckbox" }).props("message")).toBeUndefined();
  });
});
