import { globals, graphqlClient, Logger, SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT } from "@vc-frontend/core";
import { parse } from "graphql";
import type { TypedDocumentNode } from "@graphql-typed-document-node/core";

type GetOrderCardSavingRequiredQueryType = {
  order?: { id: string; cardSavingRequired?: boolean | null } | null;
};

type GetOrderCardSavingRequiredQueryVariablesType = { id: string; cultureName?: string };

/** Written by hand, not generated: `order` belongs to the storefront's schema, and codegen reads only this module's. */
const GetOrderCardSavingRequiredDocument: TypedDocumentNode<
  GetOrderCardSavingRequiredQueryType,
  GetOrderCardSavingRequiredQueryVariablesType
> = parse(`
  query GetOrderCardSavingRequired($id: String, $cultureName: String) {
    order(id: $id, cultureName: $cultureName) {
      id
      cardSavingRequired
    }
  }
`);

/**
 * Whether paying the order saves the card whatever the form sends, because a subscription of the order will charge it
 * later. When the answer can't be read, the form lets the customer choose, and the server still applies its rule.
 */
export async function getOrderCardSavingRequired(orderId: string): Promise<boolean> {
  try {
    const { data } = await graphqlClient.query({
      query: GetOrderCardSavingRequiredDocument,
      variables: { id: orderId, cultureName: globals.cultureName },
      fetchPolicy: "network-only",
      context: SUPPRESS_ERROR_NOTIFICATIONS_CONTEXT,
    });

    return data.order?.cardSavingRequired === true;
  } catch (e) {
    Logger.warn("getOrderCardSavingRequired", e);
    return false;
  }
}
