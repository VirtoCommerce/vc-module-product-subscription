using System.Collections.Generic;
using GraphQL.Types;
using Microsoft.AspNetCore.Authorization;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Xapi.Schemas;

namespace VirtoCommerce.ProductSubscription.Xapi.Commands;

public class PauseProductSubscriptionsCommandBuilder(IAuthorizationService authorizationService)
    : SubscriptionCommandBuilder<PauseProductSubscriptionsCommand, IList<Subscription>, InputPauseSubscriptionsType, NonNullGraphType<ListGraphType<NonNullGraphType<ProductSubscriptionType>>>>(authorizationService)
{
    protected override string Name => "pauseProductSubscriptions";
}

public class CancelProductSubscriptionsCommandBuilder(IAuthorizationService authorizationService)
    : SubscriptionCommandBuilder<CancelProductSubscriptionsCommand, IList<Subscription>, InputCancelSubscriptionsType, NonNullGraphType<ListGraphType<NonNullGraphType<ProductSubscriptionType>>>>(authorizationService)
{
    protected override string Name => "cancelProductSubscriptions";
}

public class SkipProductSubscriptionsCommandBuilder(IAuthorizationService authorizationService)
    : SubscriptionCommandBuilder<SkipProductSubscriptionsCommand, IList<Subscription>, InputSkipSubscriptionsType, NonNullGraphType<ListGraphType<NonNullGraphType<ProductSubscriptionType>>>>(authorizationService)
{
    protected override string Name => "skipProductSubscriptions";
}
