import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { nextTick, ref } from "vue";

const STORAGE_KEY = "vc-product-subscription:pending-choices:test-store";

// The state is global and read once: each test loads a fresh copy of the module.
async function load() {
  vi.resetModules();
  return await import("./usePendingSubscriptionChoices");
}

describe("usePendingSubscriptionChoices", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("keeps a guest's choice per product, across page loads", async () => {
    const first = (await load()).usePendingSubscriptionChoices();
    first.remember("product-1", "WEEK:2");

    expect(first.choiceFor("product-1")).toBe("WEEK:2");
    expect(first.choiceFor("product-2")).toBeUndefined();

    const afterReload = (await load()).usePendingSubscriptionChoices();
    expect(afterReload.choiceFor("product-1")).toBe("WEEK:2");
  });

  it("forgets a choice on request, and drops the storage entry when none is left", async () => {
    const { usePendingSubscriptionChoices } = await load();
    const { remember, forget, choiceFor } = usePendingSubscriptionChoices();
    remember("product-1", "MONTH:1");

    forget("product-1");

    expect(choiceFor("product-1")).toBeUndefined();
    expect(localStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it("is short-lived: a choice older than its time to live is not offered", async () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date("2026-12-01T10:00:00Z"));
    const { usePendingSubscriptionChoices, PENDING_CHOICE_TTL_MS } = await load();
    const { remember, choiceFor } = usePendingSubscriptionChoices();
    remember("product-1", "WEEK:2");

    vi.setSystemTime(Date.now() + PENDING_CHOICE_TTL_MS + 1);

    expect(choiceFor("product-1")).toBeUndefined();
    expect((await load()).usePendingSubscriptionChoices().choices.value).toEqual({});
  });

  it("ignores storage it can't read", async () => {
    localStorage.setItem(STORAGE_KEY, "not json");

    const { usePendingSubscriptionChoices } = await load();

    expect(usePendingSubscriptionChoices().choiceFor("product-1")).toBeUndefined();
  });

  it("forgets the choices of products that left the cart, once the cart is loaded", async () => {
    const { usePendingSubscriptionChoices, useForgetChoicesOutsideCart } = await load();
    const { remember, choiceFor } = usePendingSubscriptionChoices();
    remember("product-1", "WEEK:2");
    remember("product-2", "MONTH:1");

    const cart = ref<{ id?: string; items?: { productId?: string }[] }>();
    useForgetChoicesOutsideCart(cart);

    // Not loaded yet: nothing is forgotten.
    expect(choiceFor("product-1")).toBe("WEEK:2");

    cart.value = { id: "cart-1", items: [{ productId: "product-2" }] };
    await nextTick();

    expect(choiceFor("product-1")).toBeUndefined();
    expect(choiceFor("product-2")).toBe("MONTH:1");
  });
});
