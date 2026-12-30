import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useCartLineSubscription } from "./useCartLineSubscription";
import type { PreparedLineItemType } from "@vc-frontend/core";

const h = vi.hoisted(() => ({
  isAuthenticated: { value: true },
  subscriptions: new Map<string, { planId?: string; intervalUnit: string; intervalCount: number }>(),
  commonRenewalDate: undefined as string | undefined,
  choice: undefined as string | undefined,
  setSubscription: vi.fn(),
  forget: vi.fn(),
  openModal: vi.fn(),
}));

vi.mock("vue-i18n", () => ({
  useI18n: () => ({ t: (key: string, params: { count: number }) => `${key}:${params.count}` }),
}));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useUser: () => ({ isAuthenticated: h.isAuthenticated }),
  useModal: () => ({ openModal: h.openModal }),
}));

vi.mock("./useSubscriptionOffers", () => ({
  useSubscriptionOffers: () => ({
    offerFor: () => ({
      productId: "product-1",
      planId: "plan-1",
      commonRenewalDate: h.commonRenewalDate,
      intervals: [
        { unit: "WEEK", count: 2 },
        { unit: "MONTH", count: 1, isDefault: true },
      ],
    }),
  }),
}));

vi.mock("./useCartSubscriptions", () => ({
  useCurrentCartSubscriptions: () => ({
    byLineItemId: { value: h.subscriptions },
    setSubscription: h.setSubscription,
    removeSubscription: vi.fn(),
  }),
}));

vi.mock("./usePendingSubscriptionChoices", () => ({
  usePendingSubscriptionChoices: () => ({ choiceFor: () => h.choice, forget: h.forget }),
}));

const lineItem = { id: "line-1", productId: "product-1", name: "Coffee" } as PreparedLineItemType;

describe("useCartLineSubscription, a choice made as a guest", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    h.isAuthenticated.value = true;
    h.subscriptions.clear();
    h.choice = "WEEK:2";
  });

  it("offers the remembered frequency on a line that is not subscribed", () => {
    const { pendingKey, pendingLabel } = useCartLineSubscription(lineItem);

    expect(pendingKey.value).toBe("WEEK:2");
    expect(pendingLabel.value).toBe("product_subscriptions.intervals.week:2");
  });

  it("offers nothing for a frequency the offer no longer has, or on a subscribed line", () => {
    h.choice = "DAY:3";
    expect(useCartLineSubscription(lineItem).pendingKey.value).toBeUndefined();

    h.choice = "WEEK:2";
    h.subscriptions.set("line-1", { intervalUnit: "MONTH", intervalCount: 1 });
    expect(useCartLineSubscription(lineItem).pendingKey.value).toBeUndefined();
  });

  it("subscribes the line with it in one click, then forgets it", async () => {
    await useCartLineSubscription(lineItem).subscribeWithPendingChoice();

    expect(h.setSubscription).toHaveBeenCalledWith("line-1", "plan-1", "WEEK", 2);
    expect(h.forget).toHaveBeenCalledWith("product-1");
  });

  it("does not subscribe a guest", async () => {
    h.isAuthenticated.value = false;

    await useCartLineSubscription(lineItem).subscribeWithPendingChoice();

    expect(h.setSubscription).not.toHaveBeenCalled();
  });

  it("opens Purchase options with the remembered frequency preselected", () => {
    useCartLineSubscription(lineItem).openPurchaseOptions();

    expect(h.openModal).toHaveBeenCalledWith(
      expect.objectContaining({ props: expect.objectContaining({ currentKey: undefined, suggestedKey: "WEEK:2" }) }),
    );
  });
});

describe("useCartLineSubscription, the next renewal", () => {
  beforeEach(() => {
    vi.useFakeTimers({ now: new Date("2026-12-30T10:00:00Z") });
    h.commonRenewalDate = "2028-01-01T12:00:00Z";
    h.subscriptions.clear();
  });

  afterEach(() => {
    vi.useRealTimers();
    h.commonRenewalDate = undefined;
    h.subscriptions.clear();
  });

  const nextDelivery = (planId: string) => {
    h.subscriptions.set("line-1", { planId, intervalUnit: "YEAR", intervalCount: 1 });
    return useCartLineSubscription(lineItem).nextDelivery.value?.toISOString();
  };

  it("is the common date of the line's plan", () => {
    expect(nextDelivery("plan-1")).toBe("2028-01-01T12:00:00.000Z");
  });

  it("is a year from today when the offer is of another plan", () => {
    expect(nextDelivery("plan-2")).toBe("2027-12-30T10:00:00.000Z");
  });

  it("is empty for a line that is not subscribed", () => {
    expect(useCartLineSubscription(lineItem).nextDelivery.value).toBeUndefined();
  });
});
