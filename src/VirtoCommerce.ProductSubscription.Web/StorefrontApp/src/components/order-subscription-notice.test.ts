import { flushPromises, mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SubscriptionIntervalUnit } from "../api/graphql/types";
import OrderSubscriptionBadge from "./order-subscription-badge.vue";
import OrderSubscriptionNotice from "./order-subscription-notice.vue";
import type { GetOrderSubscriptionInfosQuery } from "../api/graphql/types";
import type { CustomerOrderType } from "@vc-frontend/core";

type OrderInfoType = GetOrderSubscriptionInfosQuery["orderSubscriptionInfos"][number];

const h = vi.hoisted(() => ({ getOrderSubscriptionInfos: vi.fn() }));

vi.mock("../api/graphql", () => ({ getOrderSubscriptionInfos: h.getOrderSubscriptionInfos }));

vi.mock("vue-i18n", () => ({
  useI18n: () => ({
    t: (key: string, params?: Record<string, unknown>) => (params ? `${key} ${JSON.stringify(params)}` : key),
    te: () => true,
    d: (date: Date | string) => new Date(date).toISOString().slice(0, 10),
  }),
}));

function info(orderId: string, overrides: Partial<OrderInfoType> = {}): OrderInfoType {
  return {
    orderId,
    renewalId: `renewal-${orderId}`,
    renewalNumber: `R-${orderId}`,
    renewalScheduledDate: "2026-12-01T00:00:00Z",
    isManualRenewal: false,
    paymentFailureReason: undefined,
    isPaymentRetryScheduled: false,
    nextPaymentAttemptDate: undefined,
    canChangeCard: true,
    subscriptions: [
      {
        subscriptionId: `subscription-${orderId}`,
        subscriptionNumber: `S-${orderId}`,
        productId: "product-1",
        intervalUnit: SubscriptionIntervalUnit.Month,
        intervalCount: 1,
        status: "PastDue",
        isStartedByOrder: false,
      },
    ],
    ...overrides,
  };
}

const global = {
  stubs: {
    VcAlert: {
      props: ["color", "title"],
      template: "<div :data-color='color' :data-title='title'><slot /><slot name='actions' /></div>",
    },
    VcBadge: { props: ["color", "title"], template: "<span :data-color='color' :data-title='title'><slot /></span>" },
    VcButton: { name: "VcButton", props: ["to", "color"], template: "<a><slot /></a>" },
    VcLink: { props: ["to"], template: "<a><slot /></a>" },
  },
  mocks: {
    $t: (key: string) => key,
    $d: () => "",
  },
};

async function mountNotice(orderInfo: OrderInfoType) {
  h.getOrderSubscriptionInfos.mockResolvedValue([orderInfo]);
  const wrapper = mount(OrderSubscriptionNotice, {
    props: { order: { id: orderInfo.orderId } as CustomerOrderType },
    global,
  });
  await flushPromises();
  return wrapper;
}

// The order state is kept for the session, so every test uses orders of its own.
describe("order payment failure", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("shows nothing about a payment for an order whose payment went through", async () => {
    const wrapper = await mountNotice(info("paid"));

    expect(wrapper.find("[data-test-id='order-payment-failure']").exists()).toBe(false);
    expect(wrapper.find("[data-test-id='order-subscription-notice']").exists()).toBe(true);
  });

  it("says the payment failed, why, and links Change card to the subscription", async () => {
    const wrapper = await mountNotice(info("declined", { paymentFailureReason: "CARD_DECLINED" }));
    const alert = wrapper.find("[data-test-id='order-payment-failure']");

    expect(alert.attributes("data-color")).toBe("danger");
    expect(alert.attributes("data-title")).toBe("product_subscriptions.payment_failure.title");
    expect(wrapper.find("[data-test-id='order-payment-failure-text']").text()).toBe(
      "product_subscriptions.payment_failure.reasons.CARD_DECLINED",
    );
    const button = wrapper.findComponent({ name: "VcButton" });
    expect(button.props("to")).toEqual({
      name: "ProductSubscriptions",
      query: { subscription: "subscription-declined", action: "change-card" },
    });
    // No colour of its own: the alert's actions slot gives the button the UI kit look.
    expect(button.props("color")).toBeUndefined();
    expect(wrapper.find("[data-test-id='order-payment-failure-contact-store']").exists()).toBe(false);
  });

  it("names the next attempt while a retry is scheduled, still in red", async () => {
    const wrapper = await mountNotice(
      info("retrying", {
        paymentFailureReason: "CARD_DECLINED",
        isPaymentRetryScheduled: true,
        nextPaymentAttemptDate: "2026-12-05T10:00:00Z",
      }),
    );

    expect(wrapper.find("[data-test-id='order-payment-failure']").attributes("data-color")).toBe("danger");
    expect(wrapper.find("[data-test-id='order-payment-failure-text']").text()).toBe(
      'product_subscriptions.payment_failure.reasons.CARD_DECLINED product_subscriptions.payment_failure.next_attempt {"date":"2026-12-05"}',
    );
  });

  it("asks to contact the store when the store doesn't let buyers change the card", async () => {
    const wrapper = await mountNotice(
      info("no-change", { paymentFailureReason: "RETRIES_EXHAUSTED", canChangeCard: false }),
    );

    expect(wrapper.findComponent({ name: "VcButton" }).exists()).toBe(false);
    expect(wrapper.find("[data-test-id='order-payment-failure-contact-store']").exists()).toBe(true);
  });

  it("asks for nothing while a retry is scheduled and the card can't be changed", async () => {
    const wrapper = await mountNotice(
      info("no-change-retry", {
        paymentFailureReason: "CARD_DECLINED",
        isPaymentRetryScheduled: true,
        canChangeCard: false,
      }),
    );

    expect(wrapper.findComponent({ name: "VcButton" }).exists()).toBe(false);
    expect(wrapper.find("[data-test-id='order-payment-failure-contact-store']").exists()).toBe(false);
  });

  it("shows the failure on an Order now order too, without the automatic-order note", async () => {
    const wrapper = await mountNotice(info("manual", { isManualRenewal: true, paymentFailureReason: "NO_CARD" }));

    expect(wrapper.find("[data-test-id='order-payment-failure']").exists()).toBe(true);
    expect(wrapper.find("[data-test-id='order-subscription-notice']").exists()).toBe(false);
  });

  it("marks the order in Order history with a Payment failed badge next to the Subscription one", async () => {
    h.getOrderSubscriptionInfos.mockResolvedValue([info("listed", { paymentFailureReason: "NO_CARD" })]);
    const wrapper = mount(OrderSubscriptionBadge, { props: { order: { id: "listed" } as CustomerOrderType }, global });
    await flushPromises();

    const badge = wrapper.find("[data-test-id='order-payment-failure-badge-listed']");
    expect(badge.text()).toBe("product_subscriptions.payment_failure.badge");
    expect(badge.attributes("data-color")).toBe("danger");
    expect(badge.attributes("data-title")).toBe("product_subscriptions.payment_failure.reasons.NO_CARD");
    expect(wrapper.find("[data-test-id='order-subscription-badge-listed']").exists()).toBe(true);
  });
});
