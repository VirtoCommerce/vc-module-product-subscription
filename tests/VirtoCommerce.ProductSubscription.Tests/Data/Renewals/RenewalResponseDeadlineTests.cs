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
using VirtoCommerce.ProductSubscription.Data.Renewals;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// A review or a payment confirmation waits as long as the store's customer response time, then the delivery is skipped
/// or the payment fails.
/// </summary>
[Trait("Category", "Unit")]
public class RenewalResponseDeadlineTests
{
    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task PaymentConfirmation_WaitsTheDefault24Hours()
    {
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.RequiresAction };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        var start = _harness.Now;

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.PaymentActionRequired);
        renewal.NextProcessingDate.Should().Be(start.AddHours(24));
    }

    [Fact]
    public async Task PaymentConfirmation_WaitsTheStoreResponseTime()
    {
        SetResponseHours(6);
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.RequiresAction };
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        var start = _harness.Now;

        await _harness.Processor.ProcessDueAsync();

        _harness.GetRenewalsOf(subscription.Id).Single().NextProcessingDate.Should().Be(start.AddHours(6));
    }

    [Fact]
    public async Task Review_WaitsTheStoreResponseTime_ThenSkipsTheDelivery()
    {
        SetResponseHours(12);
        MakeItemsUnavailable();
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        var start = _harness.Now;

        await _harness.Processor.ProcessDueAsync();

        var renewal = _harness.GetRenewalsOf(subscription.Id).Single();
        renewal.State.Should().Be(RenewalState.ReviewRequired);
        renewal.NextProcessingDate.Should().Be(start.AddHours(12));

        _harness.Now = start.AddHours(11);
        await _harness.Processor.ProcessDueAsync();
        _harness.GetRenewal(renewal.Id).State.Should().Be(RenewalState.ReviewRequired);

        _harness.Now = start.AddHours(12);
        await _harness.Processor.ProcessDueAsync();
        _harness.GetRenewal(renewal.Id).State.Should().Be(RenewalState.Skipped);
    }

    [Fact]
    public async Task ResponseTime_IsAtLeastOneHour()
    {
        SetResponseHours(0);
        MakeItemsUnavailable();
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        var start = _harness.Now;

        await _harness.Processor.ProcessDueAsync();

        _harness.GetRenewalsOf(subscription.Id).Single().NextProcessingDate.Should().Be(start.AddHours(1));
    }

    private void SetResponseHours(int hours)
    {
        _harness.Store.Settings.Add(new ObjectSettingEntry { Name = ModuleConstants.Settings.Store.CustomerResponseHours.Name, Value = hours });
    }

    private void MakeItemsUnavailable()
    {
        _harness.CartBuilder
            .Setup(x => x.BuildAsync(It.IsAny<Renewal>(), It.IsAny<IList<Subscription>>()))
            .ReturnsAsync((Renewal renewal, IList<Subscription> _) =>
            {
                var result = new RenewalCartResult();
                foreach (var item in renewal.Items)
                {
                    var copy = (RenewalItem)item.Clone();
                    copy.IsAvailable = false;
                    copy.Message = "This product is not available right now.";
                    result.Items.Add(copy);
                }

                return result;
            });
    }
}
