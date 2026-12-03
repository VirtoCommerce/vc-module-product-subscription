using System;
using System.Threading.Tasks;
using FluentAssertions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// VCST-7017: a frequency change re-plans the next delivery from the last order. After a skip it must not bring the
/// skipped delivery back: the next delivery stays where the skip moved it, or later.
/// </summary>
[Trait("Category", "Unit")]
public class SubscriptionFrequencyChangeTests
{
    private readonly RenewalTestHarness _harness = new();

    // Every 10 days, last order 5 days ago, next delivery in 5 days (the one the customer skips).
    private Subscription AddTenDaySubscription(Action<Subscription> configure = null)
    {
        return _harness.AddSubscription("customer-1", _harness.Now.AddDays(5), x =>
        {
            x.IntervalUnit = SubscriptionIntervalUnit.Day;
            x.IntervalCount = 10;
            x.LastOrderDate = _harness.Now.AddDays(-5);
            configure?.Invoke(x);
        });
    }

    [Fact]
    public async Task FrequencyChangeAfterSkip_KeepsTheSkip()
    {
        var subscription = AddTenDaySubscription();
        var skipped = subscription.NextOrderDate;

        await _harness.Manager.SkipNextAsync(subscription.Id);
        var afterSkip = _harness.GetSubscription(subscription.Id).NextOrderDate;

        // Weekly from the last order would be in 2 days, i.e. before the skipped delivery.
        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { IntervalUnit = SubscriptionIntervalUnit.Week, IntervalCount = 1 });

        var current = _harness.GetSubscription(subscription.Id);
        current.IntervalUnit.Should().Be(SubscriptionIntervalUnit.Week);
        current.NextOrderDate.Should().BeAfter(skipped);
        current.NextOrderDate.Should().Be(afterSkip);
    }

    [Fact]
    public async Task FrequencyChangeAfterSkipOfAnOpenRenewal_KeepsTheSkip()
    {
        var renewalId = Guid.NewGuid().ToString("N");
        var subscription = AddTenDaySubscription(x => x.CurrentRenewalId = renewalId);
        _harness.AddRenewal(NewRenewal(renewalId, subscription));
        var skipped = subscription.NextOrderDate;

        await _harness.Processor.SkipAsync(renewalId);

        var afterSkip = _harness.GetSubscription(subscription.Id).NextOrderDate;

        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { IntervalUnit = SubscriptionIntervalUnit.Week, IntervalCount = 1 });

        var current = _harness.GetSubscription(subscription.Id);
        current.NextOrderDate.Should().BeAfter(skipped);
        current.NextOrderDate.Should().Be(afterSkip);
    }

    [Fact]
    public async Task LongerFrequencyAfterSkip_PlansFromTheNewFrequency()
    {
        var subscription = AddTenDaySubscription();

        await _harness.Manager.SkipNextAsync(subscription.Id);
        var afterSkip = _harness.GetSubscription(subscription.Id).NextOrderDate;

        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { IntervalUnit = SubscriptionIntervalUnit.Day, IntervalCount = 30 });

        var current = _harness.GetSubscription(subscription.Id);
        current.NextOrderDate.Should().Be(subscription.LastOrderDate!.Value.AddDays(30));
        current.NextOrderDate.Should().BeAfter(afterSkip);
    }

    [Fact]
    public async Task FrequencyChangeWithoutSkip_PlansFromTheLastOrder()
    {
        var subscription = AddTenDaySubscription(x => x.NextOrderDate = _harness.Now.AddDays(20));

        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { IntervalUnit = SubscriptionIntervalUnit.Week, IntervalCount = 2 });

        _harness.GetSubscription(subscription.Id).NextOrderDate.Should().Be(subscription.LastOrderDate!.Value.AddDays(14));
    }

    [Fact]
    public async Task FrequencyChangeAfterTheSkippedDeliveryWasFollowedByAnOrder_PlansFromThatOrder()
    {
        // An order went out after the skipped date: the skip is history.
        var lastOrder = _harness.Now.AddDays(-1);
        var subscription = AddTenDaySubscription(x =>
        {
            x.SkippedOrderDate = lastOrder.AddDays(-2);
            x.LastOrderDate = lastOrder;
            x.NextOrderDate = _harness.Now.AddDays(30);
        });

        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { IntervalUnit = SubscriptionIntervalUnit.Week, IntervalCount = 1 });

        _harness.GetSubscription(subscription.Id).NextOrderDate.Should().Be(lastOrder.AddDays(7));
    }

    [Fact]
    public async Task PickedDateAfterSkip_ReplacesTheSkip()
    {
        var subscription = AddTenDaySubscription();

        await _harness.Manager.SkipNextAsync(subscription.Id);
        await _harness.Manager.ChangeAsync(subscription.Id, new SubscriptionChange { NextOrderDate = _harness.Now.AddDays(10) });

        _harness.GetSubscription(subscription.Id).SkippedOrderDate.Should().BeNull();
    }

    private Renewal NewRenewal(string id, Subscription subscription)
    {
        return new Renewal
        {
            Id = id,
            Number = $"REN-{id[..6]}",
            StoreId = RenewalTestHarness.StoreId,
            CustomerId = subscription.CustomerId,
            Currency = "USD",
            State = RenewalState.Scheduled,
            ScheduledDate = subscription.NextOrderDate,
            CutoffDate = subscription.NextOrderDate,
            NextProcessingDate = _harness.Now,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Items = [new RenewalItem { SubscriptionId = subscription.Id, ProductId = subscription.ProductId, ProductName = subscription.ProductName, Quantity = subscription.Quantity }],
        };
    }
}
