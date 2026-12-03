import { describe, expect, it, vi } from "vitest";
import en from "../locales/en.json";
import { paymentFailureColor, useRenewalReasons } from "./useRenewalReasons";

vi.mock("vue-i18n", async (importOriginal) => {
  const actual = await importOriginal<typeof import("vue-i18n")>();
  const messages = (await import("../locales/en.json")).default;
  const i18n = actual.createI18n({ legacy: false, locale: "en", messages: { en: messages } });
  return { ...actual, useI18n: () => i18n.global };
});

const reviewReasons = en.product_subscriptions.renewal.review_reasons;
const errors = en.product_subscriptions.renewal.errors;
const failure = en.product_subscriptions.payment_failure;

describe("useRenewalReasons", () => {
  const { reviewReasonText, errorText } = useRenewalReasons();

  it("translates every review reason code the backend sends", () => {
    expect(reviewReasonText({ reviewReasonCode: "ITEMS_UNAVAILABLE" })).toBe(reviewReasons.ITEMS_UNAVAILABLE);
    expect(reviewReasonText({ reviewReasonCode: "NO_SHIPPING_METHOD" })).toBe(reviewReasons.NO_SHIPPING_METHOD);
  });

  it("shows a price increase with the totals the server formatted", () => {
    const text = reviewReasonText({
      reviewReasonCode: "PRICE_INCREASED",
      notifiedTotalMoney: { amount: 10, formattedAmount: "10,00 €" },
      previewTotalMoney: { amount: 12, formattedAmount: "12,00 €" },
    });

    expect(text).toBe("The total went up from 10,00 € to 12,00 €. Please confirm the new price.");
  });

  it("falls back to the generic text for a price increase without both totals", () => {
    expect(reviewReasonText({ reviewReasonCode: "PRICE_INCREASED" })).toBe(reviewReasons.UNHANDLED);
  });

  it("never shows a raw key for a code the storefront doesn't know", () => {
    expect(reviewReasonText({ reviewReasonCode: "SOMETHING_NEW" })).toBe(reviewReasons.UNHANDLED);
    expect(errorText("SOMETHING_NEW")).toBe(errors.UNHANDLED);
  });

  it("translates every payment error code the backend sends", () => {
    const codes = [
      "AUTHENTICATION_REQUIRED",
      "CARD_REQUIRED",
      "CARD_NEEDS_UPDATE",
      "CARD_DECLINED",
      "CARD_DECLINED_WILL_RETRY",
      "CARD_DECLINED_PROVIDER_RETRY",
      "CARD_DECLINED_ON_CAPTURE",
      "RETRIES_EXHAUSTED",
      "PAYMENT_FAILED",
      "PAYMENT_NOT_CONFIRMED",
      "PROVIDER_UNAVAILABLE",
    ] as const;

    codes.forEach((code) => expect(errorText(code)).toBe(errors[code]));
  });

  it("gives nothing without a code", () => {
    expect(reviewReasonText({ reviewReasonCode: undefined })).toBeUndefined();
    expect(errorText(undefined)).toBeUndefined();
  });

  describe("payment failure", () => {
    const { paymentFailureText } = useRenewalReasons();

    it("translates every failure reason the backend sends", () => {
      const reasons = ["CARD_DECLINED", "RETRIES_EXHAUSTED", "NO_CARD", "PAYMENT_FAILED"] as const;

      reasons.forEach((reason) =>
        expect(paymentFailureText({ reason, isRetryScheduled: false })).toBe(failure.reasons[reason]),
      );
    });

    it("adds that the card is charged again when a retry is scheduled", () => {
      const text = paymentFailureText({ reason: "CARD_DECLINED", isRetryScheduled: true });

      expect(text).toBe(`${failure.reasons.CARD_DECLINED} ${failure.retry_soon}`);
    });

    it("names the date of the next attempt", () => {
      const text = paymentFailureText({
        reason: "CARD_DECLINED",
        isRetryScheduled: true,
        nextAttemptDate: "2026-12-05T10:00:00Z",
      });

      expect(text).toContain(failure.reasons.CARD_DECLINED);
      expect(text).not.toContain(failure.retry_soon);
      expect(text).not.toContain("{date}");
    });

    it("never shows a raw key for a reason the storefront doesn't know", () => {
      expect(paymentFailureText({ reason: "SOMETHING_NEW", isRetryScheduled: false })).toBe(failure.reasons.UNHANDLED);
    });

    it("is a warning while a retry may still collect the payment, danger once it can't", () => {
      expect(paymentFailureColor({ isRetryScheduled: true })).toBe("warning");
      expect(paymentFailureColor({ isRetryScheduled: false })).toBe("danger");
    });
  });
});
