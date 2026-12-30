using System;
using System.Linq;
using FluentAssertions;
using Moq;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Data.Repositories;
using VirtoCommerce.ProductSubscription.Data.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Services;

/// <summary>The plan service validates every plan it saves, whoever saves it (it used to be the REST controller only).</summary>
[Trait("Category", "Unit")]
public class SubscriptionPlanValidationTests
{
    private readonly ValidatingPlanService _service = new();

    [Theory]
    [InlineData("", "store-1", "Enter a plan name.")]
    [InlineData("Monthly", "", "Choose a store.")]
    public void PlanWithoutNameOrStore_IsRejected(string name, string storeId, string message)
    {
        var plan = ValidPlan();
        plan.Name = name;
        plan.StoreId = storeId;

        var validate = () => _service.Check(plan);

        validate.Should().Throw<SubscriptionOperationException>().WithMessage(message);
    }

    [Fact]
    public void PlanWithoutFrequencies_IsRejected()
    {
        var plan = ValidPlan();
        plan.Intervals = [];

        var validate = () => _service.Check(plan);

        validate.Should().Throw<SubscriptionOperationException>().WithMessage("Add at least one delivery frequency.");
    }

    [Fact]
    public void PercentDiscountOver100_IsRejected()
    {
        var plan = ValidPlan();
        plan.DiscountType = SubscriptionDiscountType.Percent;
        plan.DiscountValue = 120;

        var validate = () => _service.Check(plan);

        validate.Should().Throw<SubscriptionOperationException>();
    }

    [Fact]
    public void PlanWithoutDefaultFrequency_GetsTheFirstOneAsDefault()
    {
        var plan = ValidPlan();
        plan.Intervals.Add(new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Week, Count = 2 });

        _service.Check(plan);

        plan.Intervals.Select(x => x.IsDefault).Should().Equal(true, false);
    }

    [Theory]
    [InlineData(1, 1, 90, true)]
    [InlineData(2, 29, 0, true)]
    [InlineData(null, null, 0, true)]
    [InlineData(13, 1, 0, false)]
    [InlineData(4, 31, 0, false)]
    [InlineData(1, null, 0, false)]
    [InlineData(null, 1, 0, false)]
    [InlineData(1, 1, 365, false)]
    [InlineData(1, 1, -1, false)]
    public void CommonRenewalDate_MustBeARealDate(int? month, int? day, int minTermDays, bool isValid)
    {
        var plan = YearlyPlan(month, day, minTermDays);

        var validate = () => _service.Check(plan);

        if (isValid)
        {
            validate.Should().NotThrow();
        }
        else
        {
            validate.Should().Throw<SubscriptionOperationException>();
        }
    }

    [Fact]
    public void CommonRenewalDate_WithAMonthlyFrequency_IsRejected()
    {
        var plan = YearlyPlan(1, 1, 0);
        plan.Intervals.Add(new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Month, Count = 1 });

        var validate = () => _service.Check(plan);

        validate.Should().Throw<SubscriptionOperationException>().WithMessage("A common renewal date works only with yearly frequencies.");
    }

    [Fact]
    public void ShortestFirstTerm_WithoutACommonDate_IsCleared()
    {
        var plan = YearlyPlan(null, null, 90);

        _service.Check(plan);

        plan.MinTermDays.Should().Be(0);
    }

    private static SubscriptionPlan YearlyPlan(int? month, int? day, int minTermDays)
    {
        var plan = ValidPlan();
        plan.Intervals = [new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Year, Count = 1 }];
        plan.RenewalMonth = month;
        plan.RenewalDay = day;
        plan.MinTermDays = minTermDays;
        return plan;
    }

    private static SubscriptionPlan ValidPlan() => new()
    {
        Name = "Monthly",
        StoreId = "store-1",
        Intervals = [new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Month, Count = 1 }],
    };

    private sealed class ValidatingPlanService()
        : SubscriptionPlanService(Mock.Of<Func<IProductSubscriptionRepository>>(), Mock.Of<IPlatformMemoryCache>(), Mock.Of<IEventPublisher>())
    {
        public void Check(SubscriptionPlan plan) => Validate(plan);
    }
}
