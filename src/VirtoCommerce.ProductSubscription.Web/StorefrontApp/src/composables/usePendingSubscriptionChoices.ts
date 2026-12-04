import { createGlobalState } from "@vueuse/core";
import { ref, toValue, watch } from "vue";
import { globals, Logger } from "@vc-frontend/core";
import type { MaybeRefOrGetter } from "vue";

/** How long a guest's choice is kept: long enough to sign in or register, short enough not to surprise later. */
export const PENDING_CHOICE_TTL_MS = 24 * 60 * 60 * 1000;

const STORAGE_KEY_PREFIX = "vc-product-subscription:pending-choices";

type PendingChoiceType = {
  /** The chosen frequency, as `intervalKey` builds it. */
  intervalKey: string;
  savedAt: number;
};

type PendingChoicesType = Record<string, PendingChoiceType>;

function storageKey(): string {
  return `${STORAGE_KEY_PREFIX}:${globals.storeId ?? ""}`;
}

function isFresh(choice: PendingChoiceType | undefined, now = Date.now()): choice is PendingChoiceType {
  return !!choice && typeof choice.intervalKey === "string" && now - choice.savedAt < PENDING_CHOICE_TTL_MS;
}

function read(): PendingChoicesType {
  try {
    const parsed = JSON.parse(localStorage.getItem(storageKey()) ?? "{}") as unknown;
    if (!parsed || typeof parsed !== "object") {
      return {};
    }
    const now = Date.now();
    return Object.fromEntries(
      Object.entries(parsed as PendingChoicesType).filter(([, choice]) => isFresh(choice, now)),
    );
  } catch (e) {
    Logger.warn(`usePendingSubscriptionChoices.${read.name}`, e);
    return {};
  }
}

function write(choices: PendingChoicesType): void {
  try {
    if (Object.keys(choices).length) {
      localStorage.setItem(storageKey(), JSON.stringify(choices));
    } else {
      localStorage.removeItem(storageKey());
    }
  } catch (e) {
    Logger.warn(`usePendingSubscriptionChoices.${write.name}`, e);
  }
}

// Shared by the product page and every cart line; read once per page load (signing in reloads the page).
const usePendingChoicesState = createGlobalState(() => {
  const choices = ref<PendingChoicesType>(read());

  function update(next: PendingChoicesType): void {
    choices.value = next;
    write(next);
  }

  /** The frequency a guest chose for a product they then added as a one-time purchase, while it is fresh. */
  function choiceFor(productId: string | undefined): string | undefined {
    const choice = productId ? choices.value[productId] : undefined;
    return isFresh(choice) ? choice.intervalKey : undefined;
  }

  function remember(productId: string, intervalKey: string): void {
    update({ ...choices.value, [productId]: { intervalKey, savedAt: Date.now() } });
  }

  function forget(productId: string): void {
    if (productId in choices.value) {
      const { [productId]: _removed, ...rest } = choices.value;
      update(rest);
    }
  }

  /** Forgets the choices of the products that are no longer in the cart. */
  function keepOnly(productIds: Iterable<string>): void {
    const kept = new Set(productIds);
    const entries = Object.entries(choices.value);
    const next = entries.filter(([productId]) => kept.has(productId));
    if (next.length !== entries.length) {
      update(Object.fromEntries(next));
    }
  }

  return { choices, choiceFor, remember, forget, keepOnly };
});

/**
 * A guest can't subscribe, so "Subscribe & Save" + "Add to cart" adds a one-time line. The chosen frequency is kept
 * in this browser, per product, so the cart can offer it once the guest signs in.
 */
export function usePendingSubscriptionChoices() {
  return usePendingChoicesState();
}

/** Forgets a choice once its product has left the default cart (removed, or ordered). */
export function useForgetChoicesOutsideCart(
  cartSource: MaybeRefOrGetter<{ id?: string; items?: { productId?: string }[] | null } | undefined>,
): void {
  const { keepOnly } = usePendingChoicesState();

  watch(
    () => {
      const cart = toValue(cartSource);
      // Not loaded yet: nothing can be told about its lines.
      return cart?.id && Array.isArray(cart.items)
        ? cart.items.map((item) => item.productId ?? "").join("|")
        : undefined;
    },
    (productIds) => {
      if (productIds !== undefined) {
        keepOnly(productIds.split("|").filter(Boolean));
      }
    },
    { immediate: true },
  );
}
