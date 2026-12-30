import { mount } from "@vue/test-utils";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { createI18n } from "vue-i18n";
import { CUSTOMER_ACTION_SETTINGS } from "../constants";
import en from "../locales/en.json";
import SubscriptionBenefits from "./subscription-benefits.vue";

const h = vi.hoisted(() => ({ settings: {} as Record<string, unknown> }));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useModuleSettings: () => ({ getSettingValue: (name: string) => h.settings[name] }),
}));

const benefitActions = en.product_subscriptions.purchase_options.benefit_actions;

function mountBenefits(canSkip: boolean, canPause: boolean) {
  h.settings = {
    [CUSTOMER_ACTION_SETTINGS.canSkip.name]: canSkip,
    [CUSTOMER_ACTION_SETTINGS.canPause.name]: canPause,
  };
  const i18n = createI18n({ legacy: false, locale: "en", messages: { en } });
  return mount(SubscriptionBenefits, { global: { plugins: [i18n], stubs: { VcIcon: true } } });
}

describe("subscription-benefits", () => {
  beforeEach(() => {
    h.settings = {};
  });

  it.each([
    [true, true, benefitActions.skip_pause],
    [true, false, benefitActions.skip],
    [false, true, benefitActions.pause],
    [false, false, benefitActions.default],
  ])("skip %s, pause %s: names only the allowed actions", (canSkip, canPause, text) => {
    const wrapper = mountBenefits(canSkip, canPause);

    expect(wrapper.get("[data-test-id='subscription-benefits-actions']").text()).toBe(text);
  });

  it("never promises a skip the store turned off", () => {
    const wrapper = mountBenefits(false, true);

    expect(wrapper.text()).not.toMatch(/skip/i);
    expect(wrapper.text()).toContain("cancel");
  });
});
