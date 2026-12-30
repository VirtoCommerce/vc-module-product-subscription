using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.Platform.Data.GenericCrud;
using VirtoCommerce.ProductSubscription.Core.Events;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Data.Models;
using VirtoCommerce.ProductSubscription.Data.Repositories;

namespace VirtoCommerce.ProductSubscription.Data.Services;

public class SubscriptionPlanService(
    Func<IProductSubscriptionRepository> repositoryFactory,
    IPlatformMemoryCache platformMemoryCache,
    IEventPublisher eventPublisher)
    : CrudService<SubscriptionPlan, SubscriptionPlanEntity, SubscriptionPlanChangingEvent, SubscriptionPlanChangedEvent>(repositoryFactory, platformMemoryCache, eventPublisher),
        ISubscriptionPlanService
{
    private const int MaxIntervalCount = 365;
    private const decimal FullPercent = 100;
    private const int MonthsPerYear = 12;
    // Any leap year: 29 February is a valid common date.
    private const int LeapYear = 2028;
    private const int MaxMinTermDays = 364;

    protected override Task<IList<SubscriptionPlanEntity>> LoadEntities(IRepository repository, IList<string> ids, string responseGroup)
    {
        return ((IProductSubscriptionRepository)repository).GetPlansByIdsAsync(ids, responseGroup);
    }

    protected override Task BeforeSaveChanges(IList<SubscriptionPlan> models)
    {
        foreach (var plan in models)
        {
            Validate(plan);
        }

        return base.BeforeSaveChanges(models);
    }

    /// <summary>
    /// Rejects a plan customers couldn't subscribe with (a <see cref="SubscriptionOperationException"/> with the reason),
    /// and makes exactly one frequency the default: the first one, unless one is already marked.
    /// </summary>
    protected virtual void Validate(SubscriptionPlan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.Name))
        {
            throw new SubscriptionOperationException("Enter a plan name.");
        }

        if (string.IsNullOrWhiteSpace(plan.StoreId))
        {
            throw new SubscriptionOperationException("Choose a store.");
        }

        if (plan.Intervals == null || plan.Intervals.Count == 0)
        {
            throw new SubscriptionOperationException("Add at least one delivery frequency.");
        }

        if (plan.Intervals.Any(x => x.Count < 1 || x.Count > MaxIntervalCount))
        {
            throw new SubscriptionOperationException($"Each frequency must be between 1 and {MaxIntervalCount}.");
        }

        if (plan.Intervals.GroupBy(x => (x.Unit, x.Count)).Any(x => x.Count() > 1))
        {
            throw new SubscriptionOperationException("Each frequency can be listed only once.");
        }

        ValidateRenewalDate(plan);

        if (plan.DiscountType == SubscriptionDiscountType.Percent && (plan.DiscountValue < 0 || plan.DiscountValue > FullPercent))
        {
            throw new SubscriptionOperationException("A percent discount must be between 0 and 100.");
        }

        if (plan.DiscountValue < 0)
        {
            throw new SubscriptionOperationException("The discount can't be negative.");
        }

        if (plan.Intervals.Count(x => x.IsDefault) != 1)
        {
            foreach (var interval in plan.Intervals)
            {
                interval.IsDefault = false;
            }

            plan.Intervals[0].IsDefault = true;
        }
    }

    protected virtual void ValidateRenewalDate(SubscriptionPlan plan)
    {
        if (plan.RenewalMonth == null && plan.RenewalDay == null)
        {
            plan.MinTermDays = 0;
            return;
        }

        if (plan.RenewalMonth is not (>= 1 and <= MonthsPerYear)
            || plan.RenewalDay == null
            || plan.RenewalDay < 1
            || plan.RenewalDay > DateTime.DaysInMonth(LeapYear, plan.RenewalMonth.Value))
        {
            throw new SubscriptionOperationException("The common renewal date must be a real month and day.");
        }

        if (plan.Intervals.Any(x => x.Unit != SubscriptionIntervalUnit.Year))
        {
            throw new SubscriptionOperationException("A common renewal date works only with yearly frequencies.");
        }

        if (plan.MinTermDays is < 0 or > MaxMinTermDays)
        {
            throw new SubscriptionOperationException($"The shortest first term must be between 0 and {MaxMinTermDays} days.");
        }
    }
}
