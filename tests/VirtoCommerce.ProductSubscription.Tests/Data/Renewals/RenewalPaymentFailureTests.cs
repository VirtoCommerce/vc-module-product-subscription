using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using VirtoCommerce.PaymentModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Model.Requests;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// A failed renewal leaves its order with one payment status, Declined, whatever the reason, and tells the buyer the
/// reason with a short stable code (VCST-7181).
/// </summary>
[Trait("Category", "Unit")]
public class RenewalPaymentFailureTests
{
    private readonly RenewalTestHarness _harness = new();

    private PaymentStatus OrderPaymentStatus(Renewal renewal) => _harness.GetOrder(renewal.OrderId).InPayments.Single().PaymentStatus;

    [Fact]
    public async Task HardDecline_DeclinesThePayment_AndReportsCardDeclined()
    {
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.HardDecline };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.Failed);
        OrderPaymentStatus(renewal).Should().Be(PaymentStatus.Declined);
        _harness.GetOrder(renewal.OrderId).InPayments.Single().Status.Should().Be(nameof(PaymentStatus.Declined));
        RenewalPaymentFailureReason.Of(renewal).Should().Be(RenewalPaymentFailureReason.CardDeclined);
        RenewalPaymentFailureReason.IsRetryScheduled(renewal).Should().BeFalse();
    }

    [Fact]
    public async Task RetriesExhausted_DeclinesThePayment_InsteadOfLeavingItNew()
    {
        _harness.Store.Settings.Add(new ObjectSettingEntry { Name = ModuleConstants.Settings.Store.MaxRetriesPer30Days.Name, Value = 1 });
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.SoftDecline };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.Failed);
        renewal.LastErrorCode.Should().Be(RenewalErrorCode.RetriesExhausted);
        OrderPaymentStatus(renewal).Should().Be(PaymentStatus.Declined);
        RenewalPaymentFailureReason.Of(renewal).Should().Be(RenewalPaymentFailureReason.RetriesExhausted);
    }

    [Fact]
    public async Task CardNoLongerActive_DeclinesThePayment_AndReportsNoCard()
    {
        _harness.Card.Status = StoredPaymentMethodStatus.NeedsUpdate;
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.Failed);
        OrderPaymentStatus(renewal).Should().Be(PaymentStatus.Declined);
        RenewalPaymentFailureReason.Of(renewal).Should().Be(RenewalPaymentFailureReason.NoCard);
    }

    [Fact]
    public async Task SoftDecline_WithARetryScheduled_ReportsCardDeclined_AndKeepsThePaymentOpen()
    {
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.SoftDecline };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.RetryScheduled);
        OrderPaymentStatus(renewal).Should().NotBe(PaymentStatus.Declined);
        RenewalPaymentFailureReason.Of(renewal).Should().Be(RenewalPaymentFailureReason.CardDeclined);
        RenewalPaymentFailureReason.IsRetryScheduled(renewal).Should().BeTrue();
        renewal.NextAttemptDate.Should().NotBeNull();
    }

    [Fact]
    public async Task ARetryThatSucceedsAfterTheFailure_AuthorizesThePaymentAgain()
    {
        _harness.PaymentMethod.Respond = request => request.Reason == MerchantInitiatedReason.Resubmission
            ? new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.Succeeded }
            : new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.HardDecline };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        await _harness.Processor.ProcessDueAsync();
        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        _harness.Card.Status = StoredPaymentMethodStatus.Active;

        renewal = await _harness.Processor.RetryPaymentAsync(renewal.Id);

        renewal.State.Should().Be(RenewalState.Authorized);
        OrderPaymentStatus(renewal).Should().Be(PaymentStatus.Authorized);
        RenewalPaymentFailureReason.Of(renewal).Should().BeNull();
    }

    [Theory]
    [InlineData(RenewalState.Failed, RenewalErrorCode.CardDeclined, RenewalPaymentFailureReason.CardDeclined)]
    [InlineData(RenewalState.Failed, RenewalErrorCode.CardDeclinedOnCapture, RenewalPaymentFailureReason.CardDeclined)]
    [InlineData(RenewalState.Failed, RenewalErrorCode.RetriesExhausted, RenewalPaymentFailureReason.RetriesExhausted)]
    [InlineData(RenewalState.Failed, RenewalErrorCode.CardNeedsUpdate, RenewalPaymentFailureReason.NoCard)]
    [InlineData(RenewalState.Failed, RenewalErrorCode.PaymentNotConfirmed, RenewalPaymentFailureReason.PaymentFailed)]
    [InlineData(RenewalState.Failed, RenewalErrorCode.ProviderUnavailable, RenewalPaymentFailureReason.PaymentFailed)]
    [InlineData(RenewalState.Failed, null, RenewalPaymentFailureReason.PaymentFailed)]
    [InlineData(RenewalState.RetryScheduled, RenewalErrorCode.CardDeclinedWillRetry, RenewalPaymentFailureReason.CardDeclined)]
    [InlineData(RenewalState.RetryScheduled, RenewalErrorCode.CardDeclinedProviderRetry, RenewalPaymentFailureReason.CardDeclined)]
    [InlineData(RenewalState.RetryScheduled, null, null)]
    [InlineData(RenewalState.PaymentActionRequired, RenewalErrorCode.AuthenticationRequired, null)]
    [InlineData(RenewalState.Authorized, null, null)]
    public void Reason_FollowsTheStateAndTheErrorCode(string state, string errorCode, string expected)
    {
        var renewal = new Renewal { State = state, LastErrorCode = errorCode, NextAttemptDate = DateTime.UtcNow };

        RenewalPaymentFailureReason.Of(renewal).Should().Be(expected);
    }

    [Fact]
    public void Reasons_AreUniqueAndStable()
    {
        RenewalPaymentFailureReason.All.Should().BeEquivalentTo("CARD_DECLINED", "RETRIES_EXHAUSTED", "NO_CARD", "PAYMENT_FAILED");
    }
}
