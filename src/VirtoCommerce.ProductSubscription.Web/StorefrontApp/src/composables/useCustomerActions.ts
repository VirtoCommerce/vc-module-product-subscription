import { computed } from "vue";
import { useModuleSettings } from "@vc-frontend/core";
import { CUSTOMER_ACTION_SETTINGS, MODULE_ID } from "../constants";
import type { ComputedRef } from "vue";

type CustomerActionType = keyof typeof CUSTOMER_ACTION_SETTINGS;

/**
 * Which of a text's sentence variants names the optional actions the store allows: a whole sentence per combination
 * in the locale files (`skip_pause`, `skip`, `pause`, `default`), never fragments joined on the page.
 */
export type SkipPauseVariantType = "skip_pause" | "skip" | "pause" | "default";

export function skipPauseVariant(canSkip: boolean, canPause: boolean): SkipPauseVariantType {
  if (canSkip && canPause) {
    return "skip_pause";
  }
  if (canSkip) {
    return "skip";
  }
  return canPause ? "pause" : "default";
}

/** A boolean setting as the store sends it; anything else (no value yet) is the setting's default. */
function toFlag(value: unknown, defaultValue: boolean): boolean {
  if (typeof value === "boolean") {
    return value;
  }
  if (typeof value === "string" && ["true", "false"].includes(value.toLowerCase())) {
    return value.toLowerCase() === "true";
  }
  return defaultValue;
}

/**
 * What the store lets a customer do with a subscription from the storefront: the same "Customer actions" settings that
 * fold into a subscription's `can*` fields and the emails. For texts shown before there is a subscription (the product
 * card, How subscriptions work), so they never promise an action the store turned off.
 */
export function useCustomerActions(): Record<CustomerActionType, ComputedRef<boolean>> {
  const { getSettingValue } = useModuleSettings(MODULE_ID);

  const flag = (action: CustomerActionType) =>
    computed(() =>
      toFlag(getSettingValue(CUSTOMER_ACTION_SETTINGS[action].name), CUSTOMER_ACTION_SETTINGS[action].defaultValue),
    );

  return {
    canSkip: flag("canSkip"),
    canPause: flag("canPause"),
    canChangePaymentMethod: flag("canChangePaymentMethod"),
    canOrderNow: flag("canOrderNow"),
  };
}
