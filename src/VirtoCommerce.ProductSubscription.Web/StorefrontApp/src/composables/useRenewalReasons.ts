import { useI18n } from "vue-i18n";
import type { RenewalFieldsFragment } from "../api/graphql/types";

const FALLBACK = "UNHANDLED";

type RenewalReviewType = Pick<RenewalFieldsFragment, "reviewReasonCode" | "notifiedTotalMoney" | "previewTotalMoney">;

/** A failed payment as the order page and the delivery card show it. */
export type PaymentFailureTextType = {
  reason: string;
  isRetryScheduled: boolean;
  nextAttemptDate?: string | null;
};

/** The alert and badge colour of a failed payment: a scheduled retry may still collect it, a final failure won't. */
export function paymentFailureColor(failure: Pick<PaymentFailureTextType, "isRetryScheduled">): "warning" | "danger" {
  return failure.isRetryScheduled ? "warning" : "danger";
}

/**
 * Shopper-facing text for a renewal's review reason and payment problem. The server sends stable codes (its English
 * text is for the admin and logs); the codes are enumerated in the backend module, so a newer server can send one the
 * storefront doesn't know yet, and that one gets a generic text instead of a raw key.
 */
export function useRenewalReasons() {
  const { t, te, d } = useI18n();

  function codeText(
    namespace: "renewal.review_reasons" | "renewal.errors" | "payment_failure.reasons",
    code: string,
    params?: Record<string, unknown>,
  ): string {
    const key = `product_subscriptions.${namespace}.${code}`;
    if (!te(key)) {
      return t(`product_subscriptions.${namespace}.${FALLBACK}`);
    }

    return params ? t(key, params) : t(key);
  }

  /** Why the renewal needs a review, or nothing when it doesn't. */
  function reviewReasonText(renewal: RenewalReviewType): string | undefined {
    const code = renewal.reviewReasonCode;
    if (!code) {
      return undefined;
    }

    if (code === "PRICE_INCREASED") {
      const from = renewal.notifiedTotalMoney?.formattedAmount;
      const to = renewal.previewTotalMoney?.formattedAmount;

      // Without both totals the sentence would show blanks; the generic text is better.
      return from && to
        ? codeText("renewal.review_reasons", code, { from, to })
        : codeText("renewal.review_reasons", FALLBACK);
    }

    return codeText("renewal.review_reasons", code);
  }

  /** The last payment problem, or nothing when there is none. */
  function errorText(code: string | null | undefined): string | undefined {
    return code ? codeText("renewal.errors", code) : undefined;
  }

  /**
   * Why the payment failed and whether it is charged again: the same sentence on the order page and on the delivery
   * card of Account > Subscriptions.
   */
  function paymentFailureText(failure: PaymentFailureTextType): string {
    const sentences = [codeText("payment_failure.reasons", failure.reason)];
    if (failure.isRetryScheduled) {
      sentences.push(
        failure.nextAttemptDate
          ? t("product_subscriptions.payment_failure.next_attempt", {
              date: d(new Date(failure.nextAttemptDate), "short"),
            })
          : t("product_subscriptions.payment_failure.retry_soon"),
      );
    }
    return sentences.join(" ");
  }

  return { reviewReasonText, errorText, paymentFailureText };
}
