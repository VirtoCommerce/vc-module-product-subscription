using System;
using System.Collections.Generic;
using MediatR;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Xapi.Queries;

namespace VirtoCommerce.ProductSubscription.Xapi.Commands;

/// <summary>
/// An action on several subscriptions at once (the products of one delivery): one call, one email listing them all,
/// instead of one email per product.
/// </summary>
public abstract class SubscriptionIdsCommand : IRequest<IList<Subscription>>, IHasUserId
{
    public IList<string> SubscriptionIds { get; set; } = new List<string>();
    public string UserId { get; set; }
}

public class PauseProductSubscriptionsCommand : SubscriptionIdsCommand
{
    public DateTime? ResumeDate { get; set; }
}

public class CancelProductSubscriptionsCommand : SubscriptionIdsCommand
{
    public string Reason { get; set; }
}

/// <summary>Skips the next delivery of each subscription; the dates the customer saw guard against a stale page.</summary>
public class SkipProductSubscriptionsCommand : IRequest<IList<Subscription>>, IHasUserId
{
    public IList<SkipProductSubscriptionItem> Items { get; set; } = new List<SkipProductSubscriptionItem>();
    public string UserId { get; set; }
}

public class SkipProductSubscriptionItem
{
    public string SubscriptionId { get; set; }
    public DateTime? ExpectedNextOrderDate { get; set; }
}
