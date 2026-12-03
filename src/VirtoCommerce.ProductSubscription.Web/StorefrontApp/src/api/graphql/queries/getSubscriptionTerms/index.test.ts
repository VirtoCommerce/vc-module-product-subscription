import { beforeEach, describe, expect, it, vi } from "vitest";
import { getSubscriptionTerms } from "./index";

const h = vi.hoisted(() => ({ query: vi.fn() }));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  globals: { storeId: "store-1", cultureName: "pt-BR" },
  graphqlClient: { query: h.query },
}));

describe("getSubscriptionTerms", () => {
  beforeEach(() => {
    h.query.mockReset();
    h.query.mockResolvedValue({ data: { subscriptionTerms: { version: "1", text: "Termos", hash: "hash-pt-BR" } } });
  });

  // VCST-6995: the store's terms are per language.
  it("asks for the terms in the storefront language, never from the cache", async () => {
    const terms = await getSubscriptionTerms();

    expect(terms).toEqual({ version: "1", text: "Termos", hash: "hash-pt-BR" });
    expect(h.query).toHaveBeenCalledWith(
      expect.objectContaining({
        variables: { storeId: "store-1", cultureName: "pt-BR" },
        fetchPolicy: "network-only",
      }),
    );
  });
});
