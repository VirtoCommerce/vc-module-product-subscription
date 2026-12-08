import { beforeEach, describe, expect, it, vi } from "vitest";
import { CUSTOMER_ACTION_SETTINGS, MODULE_ID } from "../constants";
import { skipPauseVariant, useCustomerActions } from "./useCustomerActions";

const h = vi.hoisted(() => ({
  settings: {} as Record<string, unknown>,
  moduleId: undefined as string | undefined,
}));

vi.mock("@vc-frontend/core", async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  useModuleSettings: (moduleId: string) => {
    h.moduleId = moduleId;
    return { getSettingValue: (name: string) => h.settings[name] };
  },
}));

describe("skipPauseVariant", () => {
  it.each([
    [true, true, "skip_pause"],
    [true, false, "skip"],
    [false, true, "pause"],
    [false, false, "default"],
  ] as const)("skip %s, pause %s -> %s", (canSkip, canPause, variant) => {
    expect(skipPauseVariant(canSkip, canPause)).toBe(variant);
  });
});

describe("useCustomerActions", () => {
  beforeEach(() => {
    h.settings = {};
  });

  it("reads the store settings of this module", () => {
    h.settings = {
      [CUSTOMER_ACTION_SETTINGS.canSkip.name]: true,
      [CUSTOMER_ACTION_SETTINGS.canPause.name]: false,
      [CUSTOMER_ACTION_SETTINGS.canChangePaymentMethod.name]: true,
      [CUSTOMER_ACTION_SETTINGS.canOrderNow.name]: true,
    };

    const actions = useCustomerActions();

    expect(h.moduleId).toBe(MODULE_ID);
    expect(actions.canSkip.value).toBe(true);
    expect(actions.canPause.value).toBe(false);
    expect(actions.canChangePaymentMethod.value).toBe(true);
    expect(actions.canOrderNow.value).toBe(true);
  });

  it("uses the backend defaults when the store has no value: only pause is on", () => {
    const actions = useCustomerActions();

    expect(actions.canSkip.value).toBe(false);
    expect(actions.canPause.value).toBe(true);
    expect(actions.canChangePaymentMethod.value).toBe(false);
    expect(actions.canOrderNow.value).toBe(false);
  });

  it("accepts a boolean sent as text", () => {
    h.settings = {
      [CUSTOMER_ACTION_SETTINGS.canSkip.name]: "True",
      [CUSTOMER_ACTION_SETTINGS.canPause.name]: "false",
      [CUSTOMER_ACTION_SETTINGS.canOrderNow.name]: "not a flag",
    };

    const actions = useCustomerActions();

    expect(actions.canSkip.value).toBe(true);
    expect(actions.canPause.value).toBe(false);
    expect(actions.canOrderNow.value).toBe(false);
  });
});
