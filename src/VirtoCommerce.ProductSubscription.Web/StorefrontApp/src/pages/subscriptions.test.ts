import { flushPromises, mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import SubscriptionsPage from "./subscriptions.vue";
import type { ProductSubscriptionFieldsFragment, RenewalFieldsFragment } from "../api/graphql/types";

const DAY_MS = 24 * 60 * 60 * 1000;

const h = vi.hoisted(() => ({
  getProductSubscriptions: vi.fn(),
  getSubscriptionRenewals: vi.fn(),
  orderProductSubscriptionNow: vi.fn(),
  pauseProductSubscription: vi.fn(),
  pauseProductSubscriptions: vi.fn(),
  cancelProductSubscription: vi.fn(),
  cancelProductSubscriptions: vi.fn(),
  skipProductSubscription: vi.fn(),
  skipSubscriptionRenewal: vi.fn(),
  openModal: vi.fn(),
  success: vi.fn(),
  warning: vi.fn(),
  error: vi.fn(),
  query: {} as Record<string, string>,
}));

vi.mock("vue-i18n", async () => {
  const { ref } = await import("vue");
  return {
    useI18n: () => ({
      t: (key: string, params?: Record<string, unknown>) => (params ? `${key} ${JSON.stringify(params)}` : key),
      d: (date: Date) => date.toISOString(),
      n: (amount: number) => String(amount),
      locale: ref("en"),
    }),
  };
});

vi.mock("vue-router", () => ({ useRoute: () => ({ query: h.query }) }));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  globals: { currencyCode: "USD" },
  Logger: { error: vi.fn(), warn: vi.fn() },
  usePageHead: vi.fn(),
  useModal: () => ({ openModal: h.openModal }),
  useNotifications: () => ({ success: h.success, warning: h.warning, error: h.error }),
}));

vi.mock("../api/graphql", () => ({
  acceptSubscriptionRenewal: vi.fn(),
  cancelProductSubscription: h.cancelProductSubscription,
  changeProductSubscription: vi.fn(),
  getProductSubscriptions: h.getProductSubscriptions,
  getSubscriptionRenewals: h.getSubscriptionRenewals,
  orderProductSubscriptionNow: h.orderProductSubscriptionNow,
  pauseProductSubscription: h.pauseProductSubscription,
  pauseProductSubscriptions: h.pauseProductSubscriptions,
  cancelProductSubscriptions: h.cancelProductSubscriptions,
  skipProductSubscriptions: vi.fn(),
  resumeProductSubscription: vi.fn(),
  retrySubscriptionRenewalPayment: vi.fn(),
  skipProductSubscription: h.skipProductSubscription,
  skipSubscriptionRenewal: h.skipSubscriptionRenewal,
}));

vi.mock("../composables/useSubscriptionOffers", () => ({
  useSubscriptionOffers: () => ({ loadOffers: vi.fn(), offerFor: () => undefined }),
}));

vi.mock("../components/purchase-options-modal.vue", () => ({ default: {} }));
vi.mock("../components/subscription-card-modal.vue", () => ({ default: {} }));
vi.mock("../components/subscription-confirm-modal.vue", () => ({ default: {} }));
vi.mock("../components/subscription-delivery.vue", async () => {
  const { defineComponent } = await import("vue");
  return {
    default: defineComponent({
      name: "SubscriptionDelivery",
      props: ["renewal", "subscriptionsById", "isNext", "busy", "busySubscriptions", "awaitingPaymentIds"],
      template: "<div />",
    }),
  };
});

function daysFromNow(days: number): string {
  return new Date(Date.now() + days * DAY_MS).toISOString();
}

function subscription(id: string, overrides: Partial<ProductSubscriptionFieldsFragment> = {}) {
  return {
    id,
    number: `S-${id}`,
    status: "Active",
    productId: `product-${id}`,
    productName: `Product ${id}`,
    quantity: 1,
    intervalUnit: "MONTH",
    intervalCount: 1,
    nextOrderDate: daysFromNow(30),
    currency: "USD",
    canSkip: true,
    canOrderNow: true,
    ...overrides,
  } as ProductSubscriptionFieldsFragment;
}

function renewal(id: string, state: string, scheduledDate: string, subscriptionIds: string[], overrides = {}) {
  return {
    id,
    number: `R-${id}`,
    state,
    scheduledDate,
    items: subscriptionIds.map((subscriptionId) => ({ subscriptionId, productId: `product-${subscriptionId}` })),
    ...overrides,
  } as unknown as RenewalFieldsFragment;
}

interface IServerType {
  subscriptions: ProductSubscriptionFieldsFragment[];
  open?: RenewalFieldsFragment[];
  recent?: RenewalFieldsFragment[];
  lastBySubscription?: Record<string, RenewalFieldsFragment>;
}

function serve({ subscriptions, open = [], recent = [], lastBySubscription = {} }: IServerType) {
  h.getProductSubscriptions.mockResolvedValue({ totalCount: subscriptions.length, items: subscriptions });
  h.getSubscriptionRenewals.mockImplementation((variables: { onlyOpen?: boolean; subscriptionId?: string }) => {
    if (variables.onlyOpen) {
      return Promise.resolve({ totalCount: open.length, items: open });
    }
    if (variables.subscriptionId) {
      const last = lastBySubscription[variables.subscriptionId];
      return Promise.resolve({ totalCount: last ? 1 : 0, items: last ? [last] : [] });
    }
    return Promise.resolve({ totalCount: recent.length, items: recent });
  });
}

async function mountPage(stubs: Record<string, unknown> = {}) {
  const wrapper = mount(SubscriptionsPage, {
    global: {
      stubs: {
        VcTypography: true,
        VcWidget: true,
        VcLoaderOverlay: true,
        VcAlert: true,
        VcButton: true,
        VcEmptyView: true,
        VcLineItems: true,
        VcBadge: true,
        ...stubs,
      },
      mocks: { $t: (key: string) => key, $d: () => "" },
    },
  });
  await flushPromises();
  return wrapper;
}

function deliveries(wrapper: Awaited<ReturnType<typeof mountPage>>) {
  return wrapper.findAllComponents({ name: "SubscriptionDelivery" });
}

async function orderNow(wrapper: Awaited<ReturnType<typeof mountPage>>, targets: ProductSubscriptionFieldsFragment[]) {
  deliveries(wrapper)[0].vm.$emit("orderNow", targets);
  await flushPromises();
  return (h.openModal.mock.lastCall?.[0] as { props: { onConfirm: () => Promise<void> } }).props.onConfirm;
}

describe("subscriptions page", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    h.query = {};
  });

  describe("change card from an order whose payment failed", () => {
    // The page scrolls to the subscription first; jsdom has no CSS.escape.
    beforeEach(() => {
      vi.stubGlobal("CSS", { escape: (value: string) => value });
    });
    it("opens the card picker for the failed delivery's subscriptions whose card can be changed", async () => {
      const a = subscription("a", { status: "PastDue", canChangePaymentMethod: true });
      const b = subscription("b", { status: "PastDue", canChangePaymentMethod: true });
      const c = subscription("c", { status: "PastDue", canChangePaymentMethod: false });
      const failed = renewal("failed", "Failed", daysFromNow(-3), ["a", "b", "c"], {
        paymentFailureReason: "CARD_DECLINED",
      });
      serve({ subscriptions: [a, b, c], lastBySubscription: { a: failed, b: failed, c: failed } });
      h.query = { subscription: "a", action: "change-card" };

      await mountPage();

      expect(h.openModal).toHaveBeenCalledTimes(1);
      expect(h.openModal.mock.lastCall?.[0].props.products).toEqual(["Product a", "Product b"]);
    });

    it("opens nothing when the store doesn't let the customer change the card", async () => {
      const a = subscription("a", { status: "PastDue", canChangePaymentMethod: false });
      serve({ subscriptions: [a], lastBySubscription: { a: renewal("failed", "Failed", daysFromNow(-3), ["a"]) } });
      h.query = { subscription: "a", action: "change-card" };

      await mountPage();

      expect(h.openModal).not.toHaveBeenCalled();
    });

    it("only scrolls to the subscription without the action", async () => {
      const a = subscription("a", { status: "PastDue", canChangePaymentMethod: true });
      serve({ subscriptions: [a], lastBySubscription: { a: renewal("failed", "Failed", daysFromNow(-3), ["a"]) } });
      h.query = { subscription: "a" };

      await mountPage();

      expect(h.openModal).not.toHaveBeenCalled();
    });
  });

  describe("deliveries", () => {
    it("keeps a past-due subscription on the page by its failed renewal, however old it is", async () => {
      const failed = renewal("failed", "Failed", daysFromNow(-30), ["a"], { canRetryPayment: true });
      serve({ subscriptions: [subscription("a", { status: "PastDue" })], lastBySubscription: { a: failed } });

      const wrapper = await mountPage();

      expect(deliveries(wrapper).map((x) => x.props("renewal").id)).toEqual(["failed"]);
    });

    it("drops an ordered delivery older than two weeks", async () => {
      const ordered = renewal("ordered", "Authorized", daysFromNow(-20), ["a"]);
      serve({ subscriptions: [subscription("a")], open: [ordered] });

      const wrapper = await mountPage();

      expect(deliveries(wrapper).map((x) => x.props("renewal").id)).not.toContain("ordered");
    });

    it("marks the first delivery dated today or later as the next one, not a past one", async () => {
      const ordered = renewal("ordered", "Authorized", daysFromNow(-5), ["a"]);
      serve({
        subscriptions: [subscription("a"), subscription("b", { nextOrderDate: daysFromNow(10) })],
        open: [ordered],
      });

      const wrapper = await mountPage();

      const [past, upcoming] = deliveries(wrapper);
      expect(past.props("renewal").id).toBe("ordered");
      expect(past.props("isNext")).toBe(false);
      expect(upcoming.props("isNext")).toBe(true);
    });

    it("passes the subscriptions whose last order still waits for its payment", async () => {
      serve({
        subscriptions: [subscription("a"), subscription("b"), subscription("c")],
        open: [
          renewal("ordered", "Ordered", daysFromNow(-20), ["a"]),
          renewal("retry", "RetryScheduled", daysFromNow(-2), ["b"]),
          renewal("authorized", "Authorized", daysFromNow(-1), ["c"]),
        ],
      });

      const wrapper = await mountPage();

      expect(deliveries(wrapper)[0].props("awaitingPaymentIds")).toEqual(["a", "b"]);
    });
  });

  describe("order now", () => {
    const a = subscription("a");
    const b = subscription("b");

    beforeEach(() => {
      serve({ subscriptions: [a, b] });
    });

    it("says the order is placed when every order went through", async () => {
      h.orderProductSubscriptionNow.mockImplementation(({ subscriptionId }: { subscriptionId: string }) =>
        Promise.resolve(renewal(`r-${subscriptionId}`, "Authorized", daysFromNow(0), [subscriptionId])),
      );
      const wrapper = await mountPage();

      await (
        await orderNow(wrapper, [a, b])
      )();

      expect(h.orderProductSubscriptionNow).toHaveBeenCalledTimes(2);
      expect(h.success).toHaveBeenCalledWith(
        expect.objectContaining({ text: "product_subscriptions.deliveries.ordered" }),
      );
    });

    it("warns instead of reporting success when an order needs the customer", async () => {
      h.orderProductSubscriptionNow.mockResolvedValue(renewal("r-a", "PaymentActionRequired", daysFromNow(0), ["a"]));
      const wrapper = await mountPage();

      await (
        await orderNow(wrapper, [a])
      )();

      expect(h.success).not.toHaveBeenCalled();
      expect(h.warning).toHaveBeenCalledWith(
        expect.objectContaining({ text: "product_subscriptions.deliveries.ordered_needs_action" }),
      );
    });

    it("orders a prepared delivery once, for all its subscriptions", async () => {
      h.orderProductSubscriptionNow.mockResolvedValue(renewal("r-ab", "Authorized", daysFromNow(0), ["a", "b"]));
      const wrapper = await mountPage();

      await (
        await orderNow(wrapper, [a, b])
      )();

      expect(h.orderProductSubscriptionNow).toHaveBeenCalledTimes(1);
      expect(h.success).toHaveBeenCalled();
    });

    it("keeps going past a failed order, reloads the page and names the product that failed", async () => {
      h.orderProductSubscriptionNow
        .mockRejectedValueOnce(new Error("declined"))
        .mockResolvedValueOnce(renewal("r-b", "Authorized", daysFromNow(0), ["b"]));
      const wrapper = await mountPage();
      h.getProductSubscriptions.mockClear();

      await expect((await orderNow(wrapper, [a, b]))()).resolves.toBeUndefined();

      expect(h.orderProductSubscriptionNow).toHaveBeenCalledTimes(2);
      expect(h.getProductSubscriptions).toHaveBeenCalled();
      expect(h.success).not.toHaveBeenCalled();
      expect(h.error).toHaveBeenCalledWith(
        expect.objectContaining({ text: expect.stringContaining('"products":"Product a"') as string }),
      );
    });

    it("keeps the error in the dialog when every order failed, after reloading the page", async () => {
      const declined = new Error("declined");
      h.orderProductSubscriptionNow.mockRejectedValue(declined);
      const wrapper = await mountPage();
      h.getProductSubscriptions.mockClear();

      await expect((await orderNow(wrapper, [a, b]))()).rejects.toBe(declined);

      expect(h.getProductSubscriptions).toHaveBeenCalled();
      expect(h.error).not.toHaveBeenCalled();
    });
  });

  describe("skip from an out-of-date page", () => {
    const refused = (reason: string) =>
      Object.assign(new Error("refused"), {
        graphQLErrors: [{ extensions: { code: "SUBSCRIPTION_ERROR", data: { reason } } }],
      });

    async function skip(wrapper: Awaited<ReturnType<typeof mountPage>>) {
      deliveries(wrapper)[0].vm.$emit("renewalAction", {
        action: "skip",
        renewal: deliveries(wrapper)[0].props("renewal"),
      });
      await flushPromises();
      return (h.openModal.mock.lastCall?.[0] as { props: { onConfirm: () => Promise<void> } }).props.onConfirm;
    }

    it("closes the dialog, says the delivery was already skipped and shows the page as it is now", async () => {
      const shown = renewal("r1", "Notified", daysFromNow(3), ["a"]);
      serve({ subscriptions: [subscription("a")], open: [shown] });
      h.skipSubscriptionRenewal.mockRejectedValueOnce(refused("DELIVERY_ALREADY_SKIPPED"));
      const wrapper = await mountPage();
      // Another tab skipped it: the server has no open delivery any more, only the one after it.
      serve({ subscriptions: [subscription("a", { nextOrderDate: daysFromNow(33) })] });

      await expect((await skip(wrapper))()).resolves.toBeUndefined();

      expect(h.skipSubscriptionRenewal).toHaveBeenCalledExactlyOnceWith({ renewalId: "r1" });
      expect(h.error).toHaveBeenCalledWith(
        expect.objectContaining({ text: "product_subscriptions.errors.reasons.DELIVERY_ALREADY_SKIPPED" }),
      );
      expect(deliveries(wrapper).map((x) => x.props("renewal").id)).not.toContain("r1");
      expect(h.success).not.toHaveBeenCalled();
    });

    it("says an upcoming delivery changed, and reloads it with its new date", async () => {
      const a = subscription("a", { nextOrderDate: daysFromNow(10) });
      serve({ subscriptions: [a] });
      h.skipProductSubscription.mockRejectedValueOnce(refused("DELIVERY_DATE_CHANGED"));
      const wrapper = await mountPage();
      const moved = daysFromNow(15);
      serve({ subscriptions: [subscription("a", { nextOrderDate: moved })] });

      await expect((await skip(wrapper))()).resolves.toBeUndefined();

      expect(h.skipProductSubscription).toHaveBeenCalledExactlyOnceWith({
        subscriptionId: "a",
        expectedNextOrderDate: a.nextOrderDate,
      });
      expect(h.error).toHaveBeenCalledWith(
        expect.objectContaining({ text: "product_subscriptions.errors.reasons.DELIVERY_DATE_CHANGED" }),
      );
      expect(deliveries(wrapper)[0].props("renewal").scheduledDate).toBe(moved);
    });

    it("keeps any other refusal in the dialog", async () => {
      serve({ subscriptions: [subscription("a")], open: [renewal("r1", "Notified", daysFromNow(3), ["a"])] });
      const other = new Error("network");
      h.skipSubscriptionRenewal.mockRejectedValueOnce(other);
      const wrapper = await mountPage();

      await expect((await skip(wrapper))()).rejects.toBe(other);

      expect(h.error).not.toHaveBeenCalled();
    });
  });

  it("pauses all products of a delivery in one call, so the customer gets one email", async () => {
    const a = subscription("a", { canPause: true });
    const b = subscription("b", { canPause: true });
    serve({ subscriptions: [a, b] });
    h.pauseProductSubscriptions.mockResolvedValueOnce([{}, {}]);
    const wrapper = await mountPage();

    deliveries(wrapper)[0].vm.$emit("pause", [a, b]);
    await flushPromises();
    const { onConfirm } = (h.openModal.mock.lastCall?.[0] as { props: { onConfirm: () => Promise<void> } }).props;
    await onConfirm();

    expect(h.pauseProductSubscriptions).toHaveBeenCalledExactlyOnceWith({ subscriptionIds: ["a", "b"] });
    expect(h.pauseProductSubscription).not.toHaveBeenCalled();
    expect(h.success).toHaveBeenCalled();
  });

  it("pauses one product with the single call", async () => {
    const a = subscription("a", { canPause: true });
    serve({ subscriptions: [a] });
    h.pauseProductSubscription.mockResolvedValueOnce({});
    const wrapper = await mountPage();

    deliveries(wrapper)[0].vm.$emit("pause", [a]);
    await flushPromises();
    const { onConfirm } = (h.openModal.mock.lastCall?.[0] as { props: { onConfirm: () => Promise<void> } }).props;
    await onConfirm();

    expect(h.pauseProductSubscription).toHaveBeenCalledExactlyOnceWith({ subscriptionId: "a" });
    expect(h.pauseProductSubscriptions).not.toHaveBeenCalled();
  });

  it("cancels all products of a delivery in one call; a refusal stays in the dialog", async () => {
    const a = subscription("a");
    const b = subscription("b");
    serve({ subscriptions: [a, b] });
    h.cancelProductSubscriptions.mockRejectedValueOnce(new Error("refused"));
    const wrapper = await mountPage();

    deliveries(wrapper)[0].vm.$emit("cancel", [a, b]);
    await flushPromises();
    const { onConfirm } = (h.openModal.mock.lastCall?.[0] as { props: { onConfirm: () => Promise<void> } }).props;
    await expect(onConfirm()).rejects.toThrow("refused");

    expect(h.cancelProductSubscriptions).toHaveBeenCalledExactlyOnceWith({ subscriptionIds: ["a", "b"] });
  });

  describe("paused and cancelled", () => {
    // The block with its line items and buttons rendered, so the buttons of a paused subscription can be clicked.
    const inactiveStubs = {
      VcWidget: { template: "<div><slot /></div>" },
      VcLineItems: {
        props: ["items"],
        template: "<div><div v-for='item in items' :key='item.id'><slot :item='item' /></div></div>",
      },
      VcButton: { template: "<button><slot /></button>" },
    };

    it("offers Cancel next to Resume for a paused subscription; it asks first, then cancels it", async () => {
      const a = subscription("a", { status: "Paused", canResume: true, canCancel: true });
      serve({ subscriptions: [a] });
      h.cancelProductSubscription.mockResolvedValueOnce({});
      const wrapper = await mountPage(inactiveStubs);

      expect(wrapper.find("[data-test-id='subscription-resume-a']").exists()).toBe(true);
      await wrapper.find("[data-test-id='subscription-cancel-a']").trigger("click");
      expect(h.cancelProductSubscription).not.toHaveBeenCalled();

      const modal = h.openModal.mock.lastCall?.[0] as { props: { title: string; onConfirm: () => Promise<void> } };
      expect(modal.props.title).toBe("product_subscriptions.deliveries.cancel_title");

      // The reload after the cancel brings the subscription back as cancelled: Subscribe again instead of the buttons.
      serve({ subscriptions: [{ ...a, status: "Cancelled", canResume: false, canCancel: false }] });
      await modal.props.onConfirm();
      await flushPromises();

      expect(h.cancelProductSubscription).toHaveBeenCalledExactlyOnceWith({ subscriptionId: "a" });
      expect(h.success).toHaveBeenCalled();
      expect(wrapper.find("[data-test-id='subscription-cancel-a']").exists()).toBe(false);
      expect(wrapper.text()).toContain("product_subscriptions.deliveries.subscribe_again");
    });

    it("has no Cancel when the subscription can't be cancelled", async () => {
      serve({ subscriptions: [subscription("a", { status: "Paused", canResume: true, canCancel: false })] });
      const wrapper = await mountPage(inactiveStubs);

      expect(wrapper.find("[data-test-id='subscription-resume-a']").exists()).toBe(true);
      expect(wrapper.find("[data-test-id='subscription-cancel-a']").exists()).toBe(false);
    });
  });

  it("shows a paused or cancelled variation's properties, and none for a product without variations", async () => {
    const color = [{ name: "Color", label: "Color", value: "Red" }];
    serve({
      subscriptions: [
        subscription("a", { status: "Paused", variationProperties: color }),
        subscription("b", { status: "Cancelled", variationProperties: [] }),
      ],
    });
    const wrapper = await mountPage({
      VcWidget: { template: "<div><slot /></div>" },
      VcLineItems: { name: "VcLineItems", props: { items: Array, withProperties: Boolean }, template: "<div />" },
    });
    const lineItems = wrapper.findComponent({ name: "VcLineItems" });

    expect(lineItems.props("withProperties")).toBe(true);
    expect(lineItems.props("items").map((x: { properties?: unknown }) => x.properties)).toEqual([color, []]);
  });
});
