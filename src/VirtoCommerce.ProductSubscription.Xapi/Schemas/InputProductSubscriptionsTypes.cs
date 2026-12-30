using GraphQL.Types;

namespace VirtoCommerce.ProductSubscription.Xapi.Schemas;

public class InputPauseSubscriptionsType : InputObjectGraphType
{
    public InputPauseSubscriptionsType()
    {
        Name = "InputPauseProductSubscriptions";
        Description = "Pauses several subscriptions (the products of one delivery) and sends one email for all of them.";
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<StringGraphType>>>>("subscriptionIds");
        Field<DateTimeGraphType>("resumeDate");
    }
}

public class InputCancelSubscriptionsType : InputObjectGraphType
{
    public InputCancelSubscriptionsType()
    {
        Name = "InputCancelProductSubscriptions";
        Description = "Cancels several subscriptions and sends one email for all of them.";
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<StringGraphType>>>>("subscriptionIds");
        Field<StringGraphType>("reason");
    }
}

public class InputSkipSubscriptionItemType : InputObjectGraphType
{
    public InputSkipSubscriptionItemType()
    {
        Name = "InputSkipProductSubscriptionItem";
        Field<NonNullGraphType<StringGraphType>>("subscriptionId");
        Field<DateTimeGraphType>("expectedNextOrderDate")
            .Description("The next delivery date the customer saw. If the subscription has moved on since, the skip is refused.");
    }
}

public class InputSkipSubscriptionsType : InputObjectGraphType
{
    public InputSkipSubscriptionsType()
    {
        Name = "InputSkipProductSubscriptions";
        Description = "Skips the next delivery of several subscriptions and sends one email for all of them.";
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<InputSkipSubscriptionItemType>>>>("items");
    }
}
