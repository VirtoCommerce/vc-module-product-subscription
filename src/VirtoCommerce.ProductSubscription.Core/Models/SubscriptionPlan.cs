using System;
using System.Collections.Generic;
using System.Linq;
using VirtoCommerce.Platform.Core.Common;

namespace VirtoCommerce.ProductSubscription.Core.Models;

/// <summary>
/// What can be subscribed to: the frequencies offered to customers, the subscription discount,
/// and the products and categories the plan applies to.
/// </summary>
public class SubscriptionPlan : AuditableEntity, ICloneable
{
    public string StoreId { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>When several plans match a product, the plan with the highest priority wins.</summary>
    public int Priority { get; set; }

    public SubscriptionDiscountType DiscountType { get; set; } = SubscriptionDiscountType.Percent;
    public decimal DiscountValue { get; set; }

    /// <summary>
    /// With <see cref="RenewalDay"/>: the date all yearly subscriptions of this plan renew on (1 January: month 1, day 1),
    /// whenever they started. Null: each one renews a year after its own purchase.
    /// </summary>
    public int? RenewalMonth { get; set; }
    public int? RenewalDay { get; set; }

    /// <summary>
    /// For a common renewal date: when it is closer than this many days, the subscription renews on it a year later.
    /// With 90 days and 1 January, a purchase in November is first renewed fourteen months later, not after two.
    /// </summary>
    public int MinTermDays { get; set; }

    public IList<SubscriptionPlanInterval> Intervals { get; set; } = new List<SubscriptionPlanInterval>();

    public IList<string> ProductIds { get; set; } = new List<string>();
    public IList<string> CategoryIds { get; set; } = new List<string>();

    public virtual SubscriptionPlanInterval GetDefaultInterval()
    {
        return Intervals?.FirstOrDefault(x => x.IsDefault) ?? Intervals?.FirstOrDefault();
    }

    public virtual bool SupportsInterval(SubscriptionIntervalUnit unit, int count)
    {
        return Intervals?.Any(x => x.Unit == unit && x.Count == count) == true;
    }

    public virtual object Clone()
    {
        var result = (SubscriptionPlan)MemberwiseClone();
        result.Intervals = Intervals?.Select(x => (SubscriptionPlanInterval)x.Clone()).ToList();
        result.ProductIds = ProductIds?.ToList();
        result.CategoryIds = CategoryIds?.ToList();
        return result;
    }
}
