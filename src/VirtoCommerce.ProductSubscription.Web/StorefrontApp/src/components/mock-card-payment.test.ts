import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import MockCardPayment from "./mock-card-payment.vue";

const h = vi.hoisted(() => ({ query: vi.fn(), authorizePayment: vi.fn() }));

vi.mock("vue-i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("vue-router", () => ({ useRoute: () => ({ query: {} }) }));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  graphqlClient: { query: h.query },
  authorizePayment: h.authorizePayment,
  initializePayment: vi.fn().mockResolvedValue({ isSuccess: true }),
  useSavedPaymentMethods: () => ({ methodsFor: () => [], fetch: () => Promise.resolve() }),
  SavedCardPicker: { template: "<div />" },
  BankCardForm: { name: "BankCardForm", emits: ["update:valid", "submit"], template: "<div />" },
}));

async function mountForm() {
  const wrapper = mount(MockCardPayment, {
    props: { order: { id: "order-1", inPayments: [{ id: "payment-1" }] } as never },
    global: {
      stubs: {
        VcAlert: { template: "<div><slot /></div>" },
        VcButton: { template: "<button type='button'><slot /></button>" },
        VcCheckbox: { name: "VcCheckbox", props: ["modelValue", "disabled"], template: "<label><slot /></label>" },
        ThreeDsModal: true,
      },
      mocks: { $t: (key: string) => key },
    },
  });
  await flushPromises();
  return wrapper;
}

async function payWithoutSaving(wrapper: Awaited<ReturnType<typeof mountForm>>) {
  wrapper.getComponent({ name: "VcCheckbox" }).vm.$emit("update:modelValue", false);
  wrapper.getComponent({ name: "BankCardForm" }).vm.$emit("update:valid", true);
  await flushPromises();
  await wrapper.get("[data-test-id='mock-card-pay']").trigger("click");
  await flushPromises();
  return h.authorizePayment.mock.calls[0][0].parameters as { key: string; value: string }[];
}

describe("MockCardPayment", () => {
  enableAutoUnmount(afterEach);

  beforeEach(() => {
    vi.clearAllMocks();
    h.authorizePayment.mockResolvedValue({ isSuccess: true });
  });

  it("makes saving the card mandatory for an order the server requires it for", async () => {
    h.query.mockResolvedValue({ data: { order: { id: "order-1", cardSavingRequired: true } } });
    const wrapper = await mountForm();

    expect(h.query).toHaveBeenCalledWith(
      expect.objectContaining({ variables: { id: "order-1", cultureName: "en-US" }, fetchPolicy: "network-only" }),
    );
    expect(wrapper.getComponent({ name: "VcCheckbox" }).props("disabled")).toBe(true);
    expect(wrapper.text()).toContain("product_subscriptions.mock_payment.save_card_required");
    expect(await payWithoutSaving(wrapper)).toContainEqual({ key: "storeForFutureUse", value: "true" });
  });

  it.each([
    ["does not require it", () => Promise.resolve({ data: { order: { id: "order-1", cardSavingRequired: false } } })],
    ["can't be asked", () => Promise.reject(new Error("no such field"))],
  ])("lets the customer choose when the server %s", async (_, answer) => {
    h.query.mockImplementation(answer);
    const wrapper = await mountForm();

    expect(wrapper.getComponent({ name: "VcCheckbox" }).props("disabled")).toBe(false);
    expect(wrapper.text()).not.toContain("product_subscriptions.mock_payment.save_card_required");
    expect(await payWithoutSaving(wrapper)).toContainEqual({ key: "storeForFutureUse", value: "false" });
  });
});
