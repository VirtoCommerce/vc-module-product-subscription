using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VirtoCommerce.OrdersModule.Core.Model;
using VirtoCommerce.OrdersModule.Core.Services;
using VirtoCommerce.PaymentModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Model.Requests;
using VirtoCommerce.ProductSubscription.Core.Models;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Renewals;

/// <summary>
/// A digital renewal has nothing to ship, so it is paid when it is charged. With anything to deliver in the order, the
/// payment is still captured only when the order ships.
/// </summary>
[Trait("Category", "Unit")]
public class RenewalDigitalCaptureTests
{
    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task DigitalOrder_IsPaidAtOnce()
    {
        _harness.OrderLineTypes = ["Digital", "Digital"];
        _harness.PaymentMethod.Respond = Charge;

        var renewal = await RenewAsync();

        _harness.PaymentMethod.Requests.Should().ContainSingle().Which.CaptureMode.Should().Be(StoredPaymentCaptureMode.AuthorizeAndCapture);
        renewal.State.Should().Be(RenewalState.Completed);
        renewal.CapturedDate.Should().NotBeNull();
        _harness.GetOrder(renewal.OrderId).InPayments.Single().PaymentStatus.Should().Be(PaymentStatus.Paid);
        VerifyCaptures(Times.Never());
    }

    [Theory]
    [InlineData("Physical")]
    [InlineData("Digital", "Physical")]
    [InlineData("Digital", null)]
    [InlineData]
    public async Task OrderWithSomethingToDeliver_WaitsForTheShipment(params string[] productTypes)
    {
        _harness.OrderLineTypes = productTypes;
        _harness.PaymentMethod.Respond = Charge;

        var renewal = await RenewAsync();

        _harness.PaymentMethod.Requests.Should().ContainSingle().Which.CaptureMode.Should().Be(StoredPaymentCaptureMode.AuthorizeOnly);
        renewal.State.Should().Be(RenewalState.Authorized);
        VerifyCaptures(Times.Never());
    }

    [Fact]
    public async Task ProviderThatOnlyAuthorizes_DigitalOrderIsCapturedRightAfter()
    {
        _harness.OrderLineTypes = ["Digital"];
        _harness.PaymentMethod.Respond = _ => new ProcessStoredPaymentRequestResult { Outcome = ChargeOutcome.Succeeded, NewPaymentStatus = PaymentStatus.Authorized, TransactionId = "txn-1" };
        _harness.PaymentFlow.Setup(x => x.CapturePaymentAsync(It.IsAny<CaptureOrderPaymentRequest>())).ReturnsAsync(new CaptureOrderPaymentResult { Succeeded = true });

        var renewal = await RenewAsync();

        renewal.State.Should().Be(RenewalState.Completed);
        VerifyCaptures(Times.Once());
    }

    private static ProcessStoredPaymentRequestResult Charge(ProcessStoredPaymentRequest request) => new()
    {
        Outcome = ChargeOutcome.Succeeded,
        NewPaymentStatus = request.CaptureMode == StoredPaymentCaptureMode.AuthorizeAndCapture ? PaymentStatus.Paid : PaymentStatus.Authorized,
        TransactionId = "txn-1",
    };

    private async Task<Renewal> RenewAsync()
    {
        var subscription = _harness.AddSubscription("customer-1", _harness.Now);
        await _harness.Processor.ProcessDueAsync();
        return _harness.GetRenewalsOf(subscription.Id).Single();
    }

    private void VerifyCaptures(Times times)
    {
        _harness.PaymentFlow.Verify(x => x.CapturePaymentAsync(It.IsAny<CaptureOrderPaymentRequest>()), times);
    }
}
