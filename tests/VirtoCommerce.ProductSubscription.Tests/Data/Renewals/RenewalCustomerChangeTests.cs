using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Model.Requests;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Notifications;
using VirtoCommerce.ProductSubscription.Data.Renewals;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// A customer pauses, skips, cancels or changes one product of a delivery that is still being prepared: the other
/// products are recalculated and still ordered, never skipped along with it.
/// </summary>
[Trait("Category", "Unit")]
public class RenewalCustomerChangeTests
{
    private const string UnavailableProductId = "product-2";

    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task PausingTheUnavailableItemOfAReview_OrdersTheRest_InsteadOfSkippingIt()
    {
        MarkUnavailable(UnavailableProductId);
        var coffee = _harness.AddSubscription("customer-1", _harness.Now);
        var tea = _harness.AddSubscription("customer-1", _harness.Now, s => s.ProductId = UnavailableProductId);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(coffee.Id).Single();
        _harness.GetRenewalsOf(tea.Id).Single().Id.Should().Be(renewal.Id);
        renewal.State.Should().Be(RenewalState.ReviewRequired);

        await _harness.Manager.PauseAsync(tea.Id, resumeDate: null);

        renewal = _harness.GetRenewal(renewal.Id);
        renewal.State.Should().Be(RenewalState.Scheduled);
        renewal.ReviewReasonCode.Should().BeNull();

        await NextRunAsync();

        renewal = _harness.GetRenewal(renewal.Id);
        renewal.State.Should().NotBe(RenewalState.Skipped);
        renewal.OrderId.Should().NotBeNull();
        renewal.Items.Select(x => x.SubscriptionId).Should().Equal(coffee.Id);
        _harness.GetSubscription(coffee.Id).NextOrderDate.Should().BeAfter(coffee.NextOrderDate);
        _harness.Notifications.Verify(x => x.SendAsync<DeliverySkippedEmailNotification>(
            It.IsAny<IList<Subscription>>(), It.IsAny<Renewal>(), It.IsAny<Action<DeliverySkippedEmailNotification>>()), Times.Never);
        VerifyRemindersSent(Times.Once());
    }

    [Fact]
    public async Task PausingAnItemThatStillLeavesAProblem_AsksForTheReviewAgain()
    {
        MarkUnavailable(UnavailableProductId);
        var coffee = _harness.AddSubscription("customer-1", _harness.Now);
        var tea = _harness.AddSubscription("customer-1", _harness.Now, s => s.ProductId = UnavailableProductId);

        await _harness.Processor.ProcessDueAsync();
        var renewal = _harness.GetRenewalsOf(coffee.Id).Single();
        renewal.State.Should().Be(RenewalState.ReviewRequired);

        await _harness.Manager.PauseAsync(coffee.Id, resumeDate: null);
        await NextRunAsync();

        renewal = _harness.GetRenewal(renewal.Id);
        renewal.State.Should().Be(RenewalState.ReviewRequired);
        renewal.ReviewReasonCode.Should().Be(RenewalReviewReasonCode.ItemsUnavailable);
        renewal.Items.Select(x => x.SubscriptionId).Should().Equal(tea.Id);
    }

    [Fact]
    public async Task PausingAnItemBeforeTheCutoff_RecalculatesThePreview_WithoutASecondReminder_AndKeepsTheCutoff()
    {
        var coffee = _harness.AddSubscription("customer-1", _harness.Now.AddDays(2));
        var tea = _harness.AddSubscription("customer-1", _harness.Now.AddDays(2), s => s.ProductId = UnavailableProductId);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(coffee.Id).Single();
        renewal.State.Should().Be(RenewalState.Notified);
        renewal.PreviewTotal.Should().Be(20);
        var cutoff = renewal.CutoffDate;

        await _harness.Manager.PauseAsync(tea.Id, resumeDate: null);
        await NextRunAsync();

        renewal = _harness.GetRenewal(renewal.Id);
        renewal.State.Should().Be(RenewalState.Notified);
        renewal.PreviewTotal.Should().Be(10);
        renewal.NotifiedTotal.Should().Be(20, "the customer was told this total; a price increase is checked against it");
        renewal.CutoffDate.Should().Be(cutoff);
        renewal.NextProcessingDate.Should().Be(cutoff);
        VerifyRemindersSent(Times.Once());
    }

    [Fact]
    public async Task NoThirtyDayLimit_RetriesASoftDeclineOnSchedule()
    {
        _harness.Store.Settings.Add(new ObjectSettingEntry { Name = ModuleConstants.Settings.Store.MaxRetriesPer30Days.Name, Value = 0 });
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.SoftDecline };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.RetryScheduled);
        renewal.LastErrorCode.Should().Be(RenewalErrorCode.CardDeclinedWillRetry);
    }

    /// <summary>The next scheduler run, after the customer's change (the manager stamps it with the real clock).</summary>
    private Task NextRunAsync()
    {
        _harness.Now = DateTime.UtcNow.AddMinutes(1);
        return _harness.Processor.ProcessDueAsync();
    }

    private void MarkUnavailable(string productId)
    {
        _harness.CartBuilder
            .Setup(x => x.BuildAsync(It.IsAny<Renewal>(), It.IsAny<IList<Subscription>>()))
            .ReturnsAsync((Renewal renewal, IList<Subscription> _) =>
            {
                var result = new RenewalCartResult();
                foreach (var item in renewal.Items)
                {
                    var copy = (RenewalItem)item.Clone();
                    copy.IsAvailable = item.ProductId != productId;
                    copy.ListPrice = 10;
                    copy.Total = copy.IsExcluded ? 0 : 10 * copy.Quantity;
                    result.Items.Add(copy);
                }

                result.Total = result.Items.Sum(x => x.Total);
                return result;
            });
    }

    private void VerifyRemindersSent(Times times)
    {
        _harness.Notifications.Verify(x => x.SendAsync<RenewalReminderEmailNotification>(
            It.IsAny<IList<Subscription>>(), It.IsAny<Renewal>(), It.IsAny<Action<RenewalReminderEmailNotification>>()), times);
    }
}
