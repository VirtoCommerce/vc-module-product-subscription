import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick, ref } from "vue";
import PurchaseOptions from "./purchase-options.vue";
import type { Product } from "@vc-frontend/core";

type CartLineType = { id: string; sku: string; productId: string; quantity: number };

const h = vi.hoisted(() => ({
  isAuthenticated: { value: false },
  cart: undefined as unknown as { value: { id: string; items: CartLineType[] } | undefined },
  cartLoading: undefined as unknown as { value: boolean },
  warning: vi.fn(),
  remember: vi.fn(),
  forget: vi.fn(),
  choiceFor: vi.fn<(productId: string) => string | undefined>(),
  setSubscription: vi.fn(),
}));

vi.mock("vue-i18n", () => ({
  useI18n: () => ({ t: (key: string) => key }),
}));

vi.mock("vue-router", () => ({ useRoute: () => ({ fullPath: "/product/p-1" }) }));

vi.mock("@vc-frontend/core", async (importOriginal) => {
  const { ref: vueRef } = await import("vue");
  h.isAuthenticated = vueRef(false);
  h.cart = vueRef();
  h.cartLoading = vueRef(false);
  return {
    ...(await importOriginal<Record<string, unknown>>()),
    useUser: () => ({ isAuthenticated: h.isAuthenticated }),
    useShortCart: () => ({ cart: h.cart, loading: h.cartLoading }),
    useNotifications: () => ({ warning: h.warning }),
  };
});

vi.mock("../composables/useSubscriptionOffers", () => ({
  useSubscriptionOffers: () => ({
    loadOffers: async () => {},
    offerFor: () => ({
      productId: "p-1",
      planId: "plan-1",
      intervals: [
        { unit: "WEEK", count: 2, isDefault: false },
        { unit: "MONTH", count: 1, isDefault: true },
      ],
    }),
  }),
}));

vi.mock("../composables/useCartSubscriptions", () => ({
  useDefaultCartSubscriptions: () => ({
    byLineItemId: ref(new Map()),
    setSubscription: h.setSubscription,
    removeSubscription: vi.fn(),
  }),
}));

vi.mock("../composables/usePendingSubscriptionChoices", () => ({
  usePendingSubscriptionChoices: () => ({ remember: h.remember, forget: h.forget, choiceFor: h.choiceFor }),
  useForgetChoicesOutsideCart: () => {},
}));

const product = { id: "p-1", name: "Coffee" } as Product;

const stubs = {
  VcIcon: true,
  VcAlert: { template: "<div class='alert'><slot /></div>" },
  VcLink: { props: ["to"], template: "<a :data-to='JSON.stringify(to)'><slot /></a>" },
  VcCheckbox: true,
  VcSelect: true,
  PurchaseOption: {
    props: ["modelValue", "value"],
    emits: ["update:modelValue"],
    template:
      "<div><button :data-option='value' @click=\"$emit('update:modelValue', value)\" /><slot v-if='modelValue === value' /></div>",
  },
  SubscriptionFrequencyPicker: true,
  SubscriptionBenefits: true,
  HowItWorksLink: true,
};

function mountOptions() {
  return mount(PurchaseOptions, {
    props: { product },
    global: { stubs, mocks: { $t: (key: string) => key } },
  });
}

function line(quantity: number): CartLineType {
  return { id: "line-1", sku: "SKU-1", productId: "p-1", quantity };
}

// Mounted options keep watching the shared cart: each test unmounts its own.
enableAutoUnmount(afterEach);

describe("PurchaseOptions for a guest", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    h.isAuthenticated.value = false;
    h.cart.value = { id: "cart-1", items: [] };
    h.cartLoading.value = false;
    h.choiceFor.mockReturnValue(undefined);
  });

  it("tells a guest with no cart yet on the first add, which creates the cart", async () => {
    h.cart.value = undefined;
    const wrapper = mountOptions();
    await wrapper.get("[data-option='subscribe']").trigger("click");

    h.cart.value = { id: "cart-1", items: [line(1)] };
    await nextTick();

    expect(h.remember).toHaveBeenCalledWith("p-1", "MONTH:1");
    expect(h.warning).toHaveBeenCalledOnce();
  });

  it("tells a guest who chose Subscribe & Save that the product went in as a one-time purchase, and keeps the choice", async () => {
    const wrapper = mountOptions();
    await wrapper.get("[data-option='subscribe']").trigger("click");

    h.cart.value = { id: "cart-1", items: [line(1)] };
    await nextTick();

    expect(h.remember).toHaveBeenCalledWith("p-1", "MONTH:1");
    expect(h.warning).toHaveBeenCalledWith(
      expect.objectContaining({
        text: "product_subscriptions.purchase_options.guest_added_once",
        button: expect.objectContaining({
          to: { name: "SignIn", query: { returnUrl: "/product/p-1" } },
        }),
      }),
    );
    expect(wrapper.find(".purchase-options__status--guest").text()).toContain(
      "product_subscriptions.purchase_options.guest_added_once",
    );
    // The small hint stays.
    expect(wrapper.text()).toContain("product_subscriptions.purchase_options.sign_in_required");
    expect(h.setSubscription).not.toHaveBeenCalled();
  });

  it("tells the guest again when the quantity grows", async () => {
    h.cart.value = { id: "cart-1", items: [line(1)] };
    const wrapper = mountOptions();
    await wrapper.get("[data-option='subscribe']").trigger("click");
    h.warning.mockClear();

    h.cart.value = { id: "cart-1", items: [line(2)] };
    await nextTick();

    expect(h.warning).toHaveBeenCalledOnce();
  });

  it("says nothing for a one-time purchase, and forgets a choice the guest took back", async () => {
    h.cart.value = { id: "cart-1", items: [line(1)] };
    const wrapper = mountOptions();
    await wrapper.get("[data-option='subscribe']").trigger("click");
    await wrapper.get("[data-option='once']").trigger("click");

    expect(h.forget).toHaveBeenCalledWith("p-1");

    h.cart.value = { id: "cart-1", items: [line(2)] };
    await nextTick();

    expect(h.warning).not.toHaveBeenCalled();
    expect(wrapper.find(".purchase-options__status--guest").exists()).toBe(false);
  });

  it("does not take a cart that just loaded for a product just added", async () => {
    h.cart.value = undefined;
    h.cartLoading.value = true;
    h.choiceFor.mockReturnValue("WEEK:2");
    const wrapper = mountOptions();

    h.cart.value = { id: "cart-1", items: [line(1)] };
    h.cartLoading.value = false;
    await nextTick();

    expect(h.warning).not.toHaveBeenCalled();
    // The remembered choice is shown, with the notice.
    expect(wrapper.find(".purchase-options__status--guest").exists()).toBe(true);
  });

  it("leaves a signed-in shopper to the cart sync, without the guest notice", async () => {
    h.isAuthenticated.value = true;
    const wrapper = mountOptions();
    await wrapper.get("[data-option='subscribe']").trigger("click");

    h.cart.value = { id: "cart-1", items: [line(1)] };
    await flushPromises();

    expect(h.warning).not.toHaveBeenCalled();
    expect(h.remember).not.toHaveBeenCalled();
    expect(h.setSubscription).toHaveBeenCalledWith("line-1", "plan-1", "MONTH", 1);
  });
});
