import { graphqlClient, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { PauseProductSubscriptionsDocument } from "../../types";
import type { InputPauseProductSubscriptions, PauseProductSubscriptionsMutation } from "../../types";

/** One call for several subscriptions (the products of one delivery): the customer gets one email for all of them. */
export async function pauseProductSubscriptions(
  command: InputPauseProductSubscriptions,
): Promise<PauseProductSubscriptionsMutation["pauseProductSubscriptions"]> {
  const { data } = await graphqlClient.mutate({
    mutation: PauseProductSubscriptionsDocument,
    context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
    variables: { command },
  });

  return data!.pauseProductSubscriptions;
}
