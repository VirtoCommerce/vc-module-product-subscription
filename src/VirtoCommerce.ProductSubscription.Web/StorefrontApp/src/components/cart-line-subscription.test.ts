import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import CartLineSubscription from "./cart-line-subscription.vue";
import type { PreparedLineItemType } from "@vc-frontend/core";

const h = vi.hoisted(() => ({
  isAuthenticated: { value: true },
  subscribeWithPendingChoice: vi.fn(),
  dismissPendingChoice: vi.fn(),
  openPurchaseOptions: vi.fn(),
  pendingKey: { value: "WEEK:2" as string | undefined },
}));

vi.mock("vue-i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("vue-router", () => ({ useRoute: () => ({ fullPath: "/cart" }) }));

vi.mock("@vc-frontend/core", async (importOriginal) => {
  const { ref } = await import("vue");
  h.isAuthenticated = ref(true);
  return {
    ...(await importOriginal<Record<string, unknown>>()),
    useUser: () => ({ isAuthenticated: h.isAuthenticated }),
  };
});

vi.mock("../composables/useCartLineSubscription", async () => {
  const { ref } = await import("vue");
  h.pendingKey = ref<string | undefined>("WEEK:2");
  return {
    useCartLineSubscription: () => ({
      offer: ref({ productId: "product-1" }),
      subscription: ref(undefined),
      currentLabel: ref(""),
      nextDelivery: ref(undefined),
      pendingKey: h.pendingKey,
      pendingLabel: ref("Every 2 weeks"),
      openPurchaseOptions: h.openPurchaseOptions,
      subscribeWithPendingChoice: h.subscribeWithPendingChoice,
      dismissPendingChoice: h.dismissPendingChoice,
    }),
  };
});

const lineItem = { id: "line-1", productId: "product-1" } as PreparedLineItemType;

function mountLine(props: { readonly?: boolean } = {}) {
  return mount(CartLineSubscription, {
    props: { lineItem, ...props },
    global: {
      stubs: {
        VcAlert: { template: "<div class='alert'><slot /><slot name='actions' /></div>" },
        VcButton: { props: ["loading", "disabled"], template: "<button :disabled='disabled'><slot /></button>" },
        VcLink: { props: ["to"], template: "<a :data-to='JSON.stringify(to)'><slot /></a>" },
        SubscriptionSummary: true,
      },
      mocks: {
        $t: (key: string, params?: Record<string, unknown>) => (params ? `${key} ${JSON.stringify(params)}` : key),
        $d: () => "",
      },
    },
  });
}

// Mounted options keep watching the shared cart: each test unmounts its own.
enableAutoUnmount(afterEach);

describe("CartLineSubscription, a choice made as a guest", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    h.isAuthenticated.value = true;
    h.pendingKey.value = "WEEK:2";
    h.subscribeWithPendingChoice.mockResolvedValue(undefined);
  });

  it("offers a signed-in shopper to subscribe with the frequency chosen before signing in, in one click", async () => {
    const wrapper = mountLine();

    expect(wrapper.text()).toContain('product_subscriptions.cart.pending_choice {"interval":"Every 2 weeks"}');

    await wrapper.get("[data-test-id='cart-line-pending-subscribe-line-1']").trigger("click");
    await flushPromises();

    expect(h.subscribeWithPendingChoice).toHaveBeenCalledOnce();
  });

  it("lets the shopper keep the one-time purchase", async () => {
    const wrapper = mountLine();

    await wrapper.get("[data-test-id='cart-line-pending-dismiss-line-1']").trigger("click");

    expect(h.dismissPendingChoice).toHaveBeenCalledOnce();
  });

  it("shows why it failed when the subscription is refused", async () => {
    h.subscribeWithPendingChoice.mockRejectedValue(new Error("refused"));
    const wrapper = mountLine();

    await wrapper.get("[data-test-id='cart-line-pending-subscribe-line-1']").trigger("click");
    await flushPromises();

    expect(wrapper.find("[role='alert']").exists()).toBe(true);
  });

  it("shows the choice without its actions on a read-only line", () => {
    const wrapper = mountLine({ readonly: true });

    expect(wrapper.text()).toContain("product_subscriptions.cart.pending_choice");
    expect(wrapper.find("button").exists()).toBe(false);
  });

  it("tells a guest the line is a one-time purchase and links to sign in, back to the cart", () => {
    h.isAuthenticated.value = false;
    const wrapper = mountLine();

    expect(wrapper.text()).toContain("product_subscriptions.purchase_options.guest_added_once");
    expect(JSON.parse(wrapper.get("[data-test-id='cart-line-guest-sign-in-line-1']").attributes("data-to")!)).toEqual({
      name: "SignIn",
      query: { returnUrl: "/cart" },
    });
    expect(wrapper.find("button").exists()).toBe(false);
  });

  it("shows nothing without a choice", () => {
    h.pendingKey.value = undefined;

    expect(mountLine().html()).not.toContain("alert");
  });
});
