import { graphqlClient, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { SkipProductSubscriptionsDocument } from "../../types";
import type { InputSkipProductSubscriptions, SkipProductSubscriptionsMutation } from "../../types";

/** One call for several subscriptions (the products of one delivery): the customer gets one email for all of them. */
export async function skipProductSubscriptions(
  command: InputSkipProductSubscriptions,
): Promise<SkipProductSubscriptionsMutation["skipProductSubscriptions"]> {
  const { data } = await graphqlClient.mutate({
    mutation: SkipProductSubscriptionsDocument,
    context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
    variables: { command },
  });

  return data!.skipProductSubscriptions;
}
