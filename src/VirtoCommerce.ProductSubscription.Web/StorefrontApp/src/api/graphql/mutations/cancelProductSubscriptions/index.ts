import { graphqlClient, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { CancelProductSubscriptionsDocument } from "../../types";
import type { InputCancelProductSubscriptions, CancelProductSubscriptionsMutation } from "../../types";

/** One call for several subscriptions (the products of one delivery): the customer gets one email for all of them. */
export async function cancelProductSubscriptions(
  command: InputCancelProductSubscriptions,
): Promise<CancelProductSubscriptionsMutation["cancelProductSubscriptions"]> {
  const { data } = await graphqlClient.mutate({
    mutation: CancelProductSubscriptionsDocument,
    context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
    variables: { command },
  });

  return data!.cancelProductSubscriptions;
}
