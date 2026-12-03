import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { CUSTOMER_ACTION_SETTINGS } from "../constants";
import en from "../locales/en.json";
import HowItWorks from "./how-it-works.vue";

const h = vi.hoisted(() => ({ settings: {} as Record<string, unknown> }));

vi.mock("vue-i18n", async (importOriginal) => {
  const actual = await importOriginal<typeof import("vue-i18n")>();
  const messages = (await import("../locales/en.json")).default;
  const i18n = actual.createI18n({ legacy: false, locale: "en", messages: { en: messages } });
  return { ...actual, useI18n: () => i18n.global };
});

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  usePageHead: vi.fn(),
  useModuleSettings: () => ({ getSettingValue: (name: string) => h.settings[name] }),
}));

const page = en.product_subscriptions.how_it_works;
const changes = page.rules.changes;
const payment = page.rules.payment;

function mountPage(flags: Partial<Record<keyof typeof CUSTOMER_ACTION_SETTINGS, boolean>>) {
  h.settings = Object.fromEntries(
    Object.entries(flags).map(([action, value]) => [
      CUSTOMER_ACTION_SETTINGS[action as keyof typeof CUSTOMER_ACTION_SETTINGS].name,
      value,
    ]),
  );
  return mount(HowItWorks, {
    global: {
      stubs: {
        VcContainer: { template: "<div><slot /></div>" },
        VcTypography: { template: "<h1><slot /></h1>" },
        VcShape: true,
        VcButton: true,
        VcWidget: { props: ["title"], template: "<section><h2>{{ title }}</h2><slot /></section>" },
        VcList: { template: "<ul><slot /></ul>" },
        VcListItem: { props: ["description"], template: "<li>{{ description }}</li>" },
      },
      mocks: { $t: (key: string) => key },
    },
  });
}

function rule(wrapper: ReturnType<typeof mountPage>, key: string) {
  const widget = wrapper.get(`[data-test-id='how-it-works-rule-${key}']`);
  return { title: widget.get("h2").text(), items: widget.findAll("li").map((item) => item.text()) };
}

describe("how-it-works", () => {
  beforeEach(() => {
    h.settings = {};
  });

  it.each([
    [true, true, "skip_pause"],
    [true, false, "skip"],
    [false, true, "pause"],
    [false, false, "default"],
  ] as const)("skip %s, pause %s: the changes rule names only the allowed actions", (canSkip, canPause, variant) => {
    const wrapper = mountPage({ canSkip, canPause });

    const { title, items } = rule(wrapper, "changes");
    expect(title).toBe(changes.title[variant]);
    expect(items[0]).toBe(changes.manage[variant]);
    expect(items).toContain(changes.items[0]);
  });

  it("promises a skip in the lead only when the store allows it", () => {
    expect(mountPage({ canSkip: true }).get("[data-test-id='how-it-works-lead']").text()).toBe(page.lead.skip);
    expect(mountPage({ canSkip: false }).get("[data-test-id='how-it-works-lead']").text()).toBe(page.lead.default);
  });

  it("promises a card change only when the store allows it", () => {
    expect(rule(mountPage({ canChangePaymentMethod: true }), "payment").items).toEqual([
      payment.charge.change_card,
      ...payment.items,
    ]);
    expect(rule(mountPage({ canChangePaymentMethod: false }), "payment").items).toEqual([
      payment.charge.default,
      ...payment.items,
    ]);
  });

  it("offers to order now only when the store allows it", () => {
    expect(rule(mountPage({ canOrderNow: true }), "changes").items).toContain(changes.order_now);
    expect(rule(mountPage({ canOrderNow: false }), "changes").items).not.toContain(changes.order_now);
  });

  it("with the store defaults says nothing about skipping or switching cards", () => {
    const wrapper = mountPage({});

    // "that delivery is skipped" (no answer to a review) is the store's own rule, not an action offered to the customer.
    expect(wrapper.text()).not.toMatch(/\bskip(,| a | or )/i);
    expect(wrapper.text()).not.toContain("switch cards");
    expect(wrapper.text()).not.toContain(changes.order_now);
    expect(rule(wrapper, "cancel").title).toBe(page.rules.cancel.title);
  });
});
