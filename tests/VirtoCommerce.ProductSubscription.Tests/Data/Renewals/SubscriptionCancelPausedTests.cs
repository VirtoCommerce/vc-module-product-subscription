using System;
using System.Threading.Tasks;
using FluentAssertions;
using VirtoCommerce.ProductSubscription.Core.Models;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>A paused subscription can be cancelled from "Paused and cancelled" without resuming it first.</summary>
[Trait("Category", "Unit")]
public class SubscriptionCancelPausedTests
{
    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task Cancel_PausedSubscription_CancelsItAndDropsTheResumeDate()
    {
        var subscription = _harness.AddSubscription("customer-1", _harness.Now.AddDays(20));
        await _harness.Manager.PauseAsync(subscription.Id, DateTime.UtcNow.AddDays(30));

        await _harness.Manager.CancelAsync(subscription.Id, reason: null);

        var saved = _harness.GetSubscription(subscription.Id);
        saved.Status.Should().Be(SubscriptionStatus.Cancelled);
        saved.CancelledDate.Should().NotBeNull();
        saved.PausedUntil.Should().BeNull("a cancelled subscription is never resumed on that date");
    }

    [Fact]
    public async Task Cancel_PausedSubscription_PlacesNoOrderLater()
    {
        var subscription = _harness.AddSubscription("customer-1", _harness.Now.AddDays(1));
        await _harness.Manager.PauseAsync(subscription.Id, null);
        await _harness.Manager.CancelAsync(subscription.Id, reason: null);

        _harness.Now = _harness.Now.AddDays(2);
        await _harness.Processor.ProcessDueAsync();

        _harness.PaymentMethod.Requests.Should().BeEmpty();
        _harness.GetSubscription(subscription.Id).Status.Should().Be(SubscriptionStatus.Cancelled);
    }
}
