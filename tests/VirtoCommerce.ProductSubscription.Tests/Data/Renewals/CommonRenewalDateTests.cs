using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using System.Collections.Generic;
using VirtoCommerce.OrdersModule.Core.Model;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>A plan can renew everybody on one date (1 January) instead of a year after each purchase.</summary>
[Trait("Category", "Unit")]
public class CommonRenewalDateTests
{
    private const int MinTermDays = 90;

    private readonly RenewalTestHarness _harness = new();

    [Theory]
    [InlineData("2027-07-15", 0, "2028-01-01")]
    [InlineData("2026-12-30", 0, "2027-01-01")]
    [InlineData("2027-01-01", 0, "2028-01-01")]
    // Closer than the shortest term: the year after.
    [InlineData("2026-12-30", MinTermDays, "2028-01-01")]
    [InlineData("2027-10-04", MinTermDays, "2029-01-01")]
    [InlineData("2027-10-03", MinTermDays, "2028-01-01")]
    public void NextCommonDate_IsTheFirstOneFarEnough(string from, int minTermDays, string expected)
    {
        var next = SubscriptionSchedule.NextCommonDate(Utc(from).AddHours(18), 1, 1, minTermDays);

        next.Date.Should().Be(Utc(expected));
        next.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void NextCommonDate_LeapDay_FallsOnThe28thInACommonYear()
    {
        SubscriptionSchedule.NextCommonDate(Utc("2026-06-01"), 2, 29, 0).Date.Should().Be(Utc("2027-02-28"));
        SubscriptionSchedule.NextCommonDate(Utc("2027-06-01"), 2, 29, 0).Date.Should().Be(Utc("2028-02-29"));
    }

    [Fact]
    public void NextCommonDate_EveryTwoYears_AddsTheSecondYear()
    {
        SubscriptionSchedule.NextCommonDate(Utc("2027-07-15"), 1, 1, 0, years: 2).Date.Should().Be(Utc("2029-01-01"));
    }

    [Fact]
    public async Task SubscriptionOfThePlan_StartsOnTheCommonDate()
    {
        var plan = new SubscriptionPlan
        {
            Id = "plan-1",
            Name = "Membership",
            RenewalMonth = 1,
            RenewalDay = 1,
            MinTermDays = MinTermDays,
            Intervals = [new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Year, Count = 1 }],
        };
        _harness.PlanService.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync([plan]);
        var order = new CustomerOrder
        {
            Id = "order-1",
            StoreId = RenewalTestHarness.StoreId,
            CustomerId = "customer-1",
            ShoppingCartId = "cart-1",
            CreatedDate = Utc("2026-12-30"),
            Items = [new LineItem { Id = "line-1", ProductId = "product-1", Quantity = 1, PlacedPrice = 10 }],
        };

        var choice = new SubscriptionCartItem { Id = "choice-1", CartId = "cart-1", ProductId = "product-1", PlanId = plan.Id, IntervalUnit = SubscriptionIntervalUnit.Year, IntervalCount = 1 };
        var subscription = (await _harness.Manager.CreateFromOrderAsync(order, [choice], consentId: null)).Single();

        subscription.NextOrderDate.Date.Should().Be(Utc("2028-01-01"));
        subscription.RenewalMonth.Should().Be(1);
        subscription.RenewalDay.Should().Be(1);
        subscription.MinTermDays.Should().Be(MinTermDays);
    }

    [Theory]
    [InlineData("2028-01-01", "2029-01-01")]
    // Moved by hand (a late payment, an early renewal): the next one is back on the common date.
    [InlineData("2027-12-31", "2029-01-01")]
    [InlineData("2028-03-01", "2029-01-01")]
    public async Task Renewal_MovesToTheCommonDateOfTheNextYear(string due, string expected)
    {
        _harness.Now = Utc(due).AddHours(20);
        var subscription = _harness.AddSubscription("customer-1", Utc(due).AddHours(12), Yearly);

        await _harness.Processor.ProcessDueAsync();

        _harness.GetSubscription(subscription.Id).NextOrderDate.Date.Should().Be(Utc(expected));
    }

    [Fact]
    public async Task YearlySubscription_CanBeMovedUpToTwoYearsAhead()
    {
        var yearly = _harness.AddSubscription("customer-1", DateTime.UtcNow.AddMonths(1), Yearly);
        var monthly = _harness.AddSubscription("customer-1", DateTime.UtcNow.AddMonths(1));
        var date = DateTime.UtcNow.AddMonths(18);

        var moved = await _harness.Manager.ChangeAsync(yearly.Id, new SubscriptionChange { NextOrderDate = date });
        var tooFar = () => _harness.Manager.ChangeAsync(yearly.Id, new SubscriptionChange { NextOrderDate = DateTime.UtcNow.AddMonths(25) });
        var monthlyTooFar = () => _harness.Manager.ChangeAsync(monthly.Id, new SubscriptionChange { NextOrderDate = date });

        moved.NextOrderDate.Should().Be(date);
        await tooFar.Should().ThrowAsync<SubscriptionOperationException>().WithMessage("*two years*");
        await monthlyTooFar.Should().ThrowAsync<SubscriptionOperationException>().WithMessage("*one year*");
    }

    private static void Yearly(Subscription subscription)
    {
        subscription.IntervalUnit = SubscriptionIntervalUnit.Year;
        subscription.IntervalCount = 1;
        subscription.RenewalMonth = 1;
        subscription.RenewalDay = 1;
        subscription.MinTermDays = MinTermDays;
    }

    private static DateTime Utc(string date) => DateTime.SpecifyKind(DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
