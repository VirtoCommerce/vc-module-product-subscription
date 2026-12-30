import {
  EXTENSION_NAMES,
  globals,
  ROUTES,
  useCheckoutGuards,
  useExtensionRegistry,
  useNavigations,
  useUser,
} from "@vc-frontend/core";
import { defineAsyncComponent } from "vue";
import { isCartLineSubscribed } from "./composables/useCartSubscriptions";
import { useSubscriptionCheckout } from "./composables/useSubscriptionCheckout";
import { useSubscriptionOffers } from "./composables/useSubscriptionOffers";
import { MOCK_PAYMENT_TYPE_NAME, TERMS_GUARD_ID } from "./constants";
import { loadLocales } from "./i18n";
import { menuItems } from "./menu";
import { publicRoutes, routes } from "./routes";
import type { CheckoutGuardType, PreparedLineItemType, Product } from "@vc-frontend/core";

const PurchaseOptions = defineAsyncComponent(() => import("./components/purchase-options.vue"));
const CartLineSubscription = defineAsyncComponent(() => import("./components/cart-line-subscription.vue"));
const OrderLineSubscription = defineAsyncComponent(() => import("./components/order-line-subscription.vue"));
const OrderSubscriptionBadge = defineAsyncComponent(() => import("./components/order-subscription-badge.vue"));
const OrderSubscriptionNotice = defineAsyncComponent(() => import("./components/order-subscription-notice.vue"));
const CartLineSubscribeButton = defineAsyncComponent(() => import("./components/cart-line-subscribe-button.vue"));
const CheckoutSubscriptionTerms = defineAsyncComponent(() => import("./components/checkout-subscription-terms.vue"));
const MockCardPayment = defineAsyncComponent(() => import("./components/mock-card-payment.vue"));
const AddCardMock = defineAsyncComponent(() => import("./components/add-card-mock.vue"));

// The loader calls init() again on hot reload, and mergeMenuSchema would add the menu link twice.
let registered = false;

function isMockPayment({ paymentTypeName }: { paymentTypeName: string }) {
  return paymentTypeName === MOCK_PAYMENT_TYPE_NAME;
}

/**
 * Holds Place order while the cart's subscriptions are unknown or their terms aren't accepted. Its `reason` is shown next
 * to the button, so the shopper sees why it is closed; a storefront without guard reasons ignores it.
 */
function createTermsGuard(): CheckoutGuardType & { reason: () => string | undefined } {
  const { canPlaceOrder, blockReason } = useSubscriptionCheckout();
  return {
    canPlaceOrder,
    reason: () =>
      blockReason.value
        ? globals.i18n.global.t(`product_subscriptions.checkout.place_order_hints.${blockReason.value}`)
        : undefined,
  };
}

export function init(): void {
  if (registered) {
    return;
  }
  registered = true;

  const { router } = globals;
  const { isAuthenticated } = useUser();
  const { register } = useExtensionRegistry();
  const { offerFor } = useSubscriptionOffers();

  // Declared in plugin.config.ts, so they are added before anything is awaited.
  routes.forEach((route) => router.addRoute(ROUTES.ACCOUNT.NAME, route));
  publicRoutes.forEach((route) => router.addRoute(route));

  loadLocales();

  if (isAuthenticated.value) {
    useNavigations().mergeMenuSchema(menuItems);
  }

  // Subscribe & Save choice on the product page: a simple or configurable product, or the variation picked on a B2C
  // variations page. A configurable product is subscribed to with the options chosen on the page.
  register("productPage", EXTENSION_NAMES.productPage.purchaseOptions, {
    component: PurchaseOptions,
    condition: (product: Product) => !product.hasVariations,
  });

  // The same choice, compact, in each row of a variations table or list (B2B). Back in stock keeps the rows it takes.
  register("productPage", EXTENSION_NAMES.productPage.variationPurchaseOptions, {
    component: PurchaseOptions,
    condition: (product: Product) => !product.isConfigurable,
  });

  // Also loads the offers of the cart's products, which the Subscribe button's condition reads.
  register("cartLineItem", EXTENSION_NAMES.cartLineItem.details, {
    component: CartLineSubscription,
    condition: (lineItem: PreparedLineItemType) => !!lineItem.productId,
  });

  // Only for a line that can be subscribed and isn't yet: the host then shows "Save for later" as an icon next to it,
  // and a subscribed line gets its full "Save for later" button back.
  register("cartLineItem", EXTENSION_NAMES.cartLineItem.actions, {
    component: CartLineSubscribeButton,
    condition: (lineItem: PreparedLineItemType) =>
      isAuthenticated.value && !!offerFor(lineItem.productId) && !isCartLineSubscribed(lineItem.id),
  });

  // Order history: a line bought by subscription shows the cart's subscription row, read-only.
  register("orderLineItem", EXTENSION_NAMES.orderLineItem.details, {
    component: OrderLineSubscription,
    condition: () => isAuthenticated.value,
  });

  // Order history: an order a subscription placed itself on its delivery date is marked in the list and on its page.
  register("orderListItem", EXTENSION_NAMES.orderListItem.badge, {
    component: OrderSubscriptionBadge,
    condition: () => isAuthenticated.value,
  });

  register("orderDetails", EXTENSION_NAMES.orderDetails.notice, {
    component: OrderSubscriptionNotice,
    condition: () => isAuthenticated.value,
  });

  useCheckoutGuards().registerGuard(TERMS_GUARD_ID, createTermsGuard());

  register("checkoutReview", EXTENSION_NAMES.checkoutReview.beforePlaceOrder, {
    component: CheckoutSubscriptionTerms,
  });

  // The mock stored-card payment method, on the checkout payment step and the order payment page.
  register("paymentPage", MOCK_PAYMENT_TYPE_NAME, { component: MockCardPayment, condition: isMockPayment });
  register("orderPaymentPage", MOCK_PAYMENT_TYPE_NAME, { component: MockCardPayment, condition: isMockPayment });
  // Its card form on the account's payment methods page.
  register("addCardForm", MOCK_PAYMENT_TYPE_NAME, { component: AddCardMock });
}
