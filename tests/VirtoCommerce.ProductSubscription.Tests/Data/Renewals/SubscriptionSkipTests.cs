using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// A skip names the delivery the customer saw. A page left open after another skip must not skip a second delivery,
/// and the refusal says what happened to the delivery: skipped, ordered, cancelled, moved.
/// </summary>
[Trait("Category", "Unit")]
public class SubscriptionSkipTests
{
    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task SkipFromAStalePage_IsRefusedAsAlreadySkipped_AndSkipsNothingMore()
    {
        var shown = _harness.Now.AddDays(20);
        var subscription = _harness.AddSubscription("customer-1", shown);

        await _harness.Manager.SkipNextAsync(subscription.Id, shown);
        var afterFirstSkip = _harness.GetSubscription(subscription.Id).NextOrderDate;

        var staleSkip = () => _harness.Manager.SkipNextAsync(subscription.Id, shown);

        (await staleSkip.Should().ThrowAsync<SubscriptionOperationException>()).Which.Reason
            .Should().Be(SubscriptionErrorReasons.DeliveryAlreadySkipped);
        var current = _harness.GetSubscription(subscription.Id);
        current.NextOrderDate.Should().Be(afterFirstSkip);
        current.SkipCount.Should().Be(1);
    }

    [Fact]
    public async Task SkipWithoutTheShownDate_StillSkips()
    {
        var subscription = _harness.AddSubscription("customer-1", _harness.Now.AddDays(20));

        await _harness.Manager.SkipNextAsync(subscription.Id);

        _harness.GetSubscription(subscription.Id).SkipCount.Should().Be(1);
    }

    [Fact]
    public async Task SkipOfADeliveryThatWasOrdered_IsRefusedAsAlreadyOrdered()
    {
        var shown = _harness.Now.AddDays(-1);
        var subscription = _harness.AddSubscription("customer-1", shown.AddMonths(1), x => x.LastOrderDate = _harness.Now);

        var skip = () => _harness.Manager.SkipNextAsync(subscription.Id, shown);

        (await skip.Should().ThrowAsync<SubscriptionOperationException>()).Which.Reason
            .Should().Be(SubscriptionErrorReasons.DeliveryAlreadyOrdered);
        _harness.GetSubscription(subscription.Id).SkipCount.Should().Be(0);
    }

    [Fact]
    public async Task SkipOfADeliveryWhoseDateWasChanged_IsRefusedAsDateChanged()
    {
        var shown = _harness.Now.AddDays(20);
        var subscription = _harness.AddSubscription("customer-1", shown.AddDays(5));

        var skip = () => _harness.Manager.SkipNextAsync(subscription.Id, shown);

        (await skip.Should().ThrowAsync<SubscriptionOperationException>()).Which.Reason
            .Should().Be(SubscriptionErrorReasons.DeliveryDateChanged);
    }

    [Fact]
    public async Task SkipOfAPausedSubscription_IsRefusedAsNotActive()
    {
        var shown = _harness.Now.AddDays(20);
        var subscription = _harness.AddSubscription("customer-1", shown, x => x.Status = SubscriptionStatus.Paused);

        var skip = () => _harness.Manager.SkipNextAsync(subscription.Id, shown);

        (await skip.Should().ThrowAsync<SubscriptionOperationException>()).Which.Reason
            .Should().Be(SubscriptionErrorReasons.SubscriptionNotActive);
    }

    [Fact]
    public async Task SkipOfARenewalSkippedInAnotherTab_IsRefusedAsAlreadySkipped_NotAsOrdered()
    {
        var renewal = AddRenewal(RenewalState.Scheduled);
        await _harness.Processor.SkipAsync(renewal.Id);

        var staleSkip = () => _harness.Processor.SkipAsync(renewal.Id);

        (await staleSkip.Should().ThrowAsync<SubscriptionOperationException>()).Which.Reason
            .Should().Be(SubscriptionErrorReasons.DeliveryAlreadySkipped);
        _harness.GetSubscription(renewal.Items[0].SubscriptionId).SkipCount.Should().Be(1);
    }

    [Theory]
    [InlineData(RenewalState.Ordered, null, SubscriptionErrorReasons.DeliveryAlreadyOrdered)]
    [InlineData(RenewalState.Authorized, null, SubscriptionErrorReasons.DeliveryAlreadyOrdered)]
    [InlineData(RenewalState.Completed, null, SubscriptionErrorReasons.DeliveryAlreadyOrdered)]
    [InlineData(RenewalState.Failed, "order-1", SubscriptionErrorReasons.DeliveryAlreadyOrdered)]
    [InlineData(RenewalState.Failed, null, SubscriptionErrorReasons.DeliveryFailed)]
    [InlineData(RenewalState.Cancelled, null, SubscriptionErrorReasons.DeliveryCancelled)]
    public async Task SkipOfAClosedRenewal_SaysWhyItIsClosed(string state, string orderId, string reason)
    {
        var renewal = AddRenewal(state, orderId);

        var skip = () => _harness.Processor.SkipAsync(renewal.Id);

        var refusal = (await skip.Should().ThrowAsync<SubscriptionOperationException>()).Which;
        refusal.Reason.Should().Be(reason);
        refusal.Message.Should().Be(SubscriptionSkipRules.GetMessage(reason));
        _harness.GetRenewal(renewal.Id).State.Should().Be(state);
    }

    private Renewal AddRenewal(string state, string orderId = null)
    {
        var id = Guid.NewGuid().ToString("N");
        var subscription = _harness.AddSubscription("customer-1", _harness.Now.AddDays(1), x => x.CurrentRenewalId = id);
        var renewal = new Renewal
        {
            Id = id,
            Number = $"REN-{id[..6]}",
            StoreId = RenewalTestHarness.StoreId,
            CustomerId = subscription.CustomerId,
            Currency = "USD",
            State = state,
            OrderId = orderId,
            ScheduledDate = _harness.Now.AddDays(1),
            CutoffDate = _harness.Now.AddDays(1),
            NextProcessingDate = _harness.Now,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            Items = new List<RenewalItem> { new() { SubscriptionId = subscription.Id, ProductId = subscription.ProductId, ProductName = subscription.ProductName, Quantity = 1 } },
        };
        _harness.AddRenewal(renewal);
        return renewal;
    }
}
