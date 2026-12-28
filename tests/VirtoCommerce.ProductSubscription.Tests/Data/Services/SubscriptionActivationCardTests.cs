using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VirtoCommerce.OrdersModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Events;
using VirtoCommerce.PaymentModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Events;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Data.Handlers;
using VirtoCommerce.ProductSubscription.Data.Payments;
using VirtoCommerce.ProductSubscription.Tests.Data.Renewals;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Services;

/// <summary>
/// A subscription is active only with the card that paid its order (VCST-6863): never with the customer's default card,
/// never without a card. The card is recorded after the payment, so it can activate the subscriptions that wait for it.
/// </summary>
[Trait("Category", "Unit")]
public class SubscriptionActivationCardTests
{
    private const string CustomerId = "customer-1";
    private const string OrderId = "order-1";

    private readonly RenewalTestHarness _harness = new();

    [Fact]
    public async Task PaidOrderWithoutSavedCard_SubscriptionWaits_EvenWhenTheCustomerHasADefaultCard()
    {
        // Paid in another browser tab with a card that wasn't saved; the customer has an older default card.
        _harness.StoredCards.Add(Card("card-old", isDefault: true, lastUsed: _harness.Now.AddMonths(-2)));
        var order = PaidOrder();
        var subscription = WaitingSubscription();

        var activated = await _harness.Manager.ActivateForOrderAsync(order);

        activated.Should().BeEmpty();
        var saved = _harness.GetSubscription(subscription.Id);
        saved.Status.Should().Be(SubscriptionStatus.PendingActivation);
        saved.StoredPaymentMethodId.Should().BeNull("the default card didn't pay this order");
    }

    [Fact]
    public async Task CardSavedWithTheOrder_ActivatesTheSubscriptionWithIt()
    {
        _harness.StoredCards.Add(Card("card-old", isDefault: true, lastUsed: _harness.Now.AddMonths(-2)));
        _harness.StoredCards.Add(Card("card-new", initialOrderId: OrderId, lastUsed: _harness.Now));
        var order = PaidOrder();
        var subscription = WaitingSubscription();

        var activated = await _harness.Manager.ActivateForOrderAsync(order);

        activated.Should().ContainSingle();
        var saved = _harness.GetSubscription(subscription.Id);
        saved.Status.Should().Be(SubscriptionStatus.Active);
        saved.StoredPaymentMethodId.Should().Be("card-new");
    }

    [Fact]
    public async Task SavedCardChargedForTheOrder_ActivatesTheSubscriptionWithIt()
    {
        _harness.StoredCards.Add(Card("card-default", isDefault: true, lastUsed: _harness.Now.AddMonths(-2)));
        _harness.StoredCards.Add(Card("card-chosen", lastUsed: _harness.Now.AddMinutes(1)));
        var order = PaidOrder();
        var subscription = WaitingSubscription();

        await _harness.Manager.ActivateForOrderAsync(order);

        _harness.GetSubscription(subscription.Id).StoredPaymentMethodId.Should().Be("card-chosen");
    }

    [Fact]
    public async Task RequirementProvider_OrderWithSubscriptions_RequiresTheCardWithTheirConsent()
    {
        WaitingSubscription(x => x.ConsentId = "consent-1");
        var provider = new SubscriptionStoredPaymentRequirementProvider(_harness.SubscriptionSearchServiceMock.Object);

        var requirement = await provider.GetRequirementAsync(new StoredPaymentContext { OrderId = OrderId });

        requirement.IsRequired.Should().BeTrue();
        requirement.ConsentId.Should().Be("consent-1");
    }

    [Fact]
    public async Task RequirementProvider_OrderWithoutLiveSubscriptions_DoesNotRequireACard()
    {
        WaitingSubscription(x => x.Status = SubscriptionStatus.Cancelled);
        var provider = new SubscriptionStoredPaymentRequirementProvider(_harness.SubscriptionSearchServiceMock.Object);

        (await provider.GetRequirementAsync(new StoredPaymentContext { OrderId = OrderId })).IsRequired.Should().BeFalse();
        (await provider.GetRequirementAsync(new StoredPaymentContext { OrderId = "order-2" })).IsRequired.Should().BeFalse();
        (await provider.GetRequirementAsync(new StoredPaymentContext())).IsRequired.Should().BeFalse();
    }

    [Fact]
    public async Task CardSavedAfterTheOrderWasProcessed_ActivatesTheWaitingSubscription()
    {
        var order = PaidOrder();
        _harness.AddOrder(order);
        var subscription = WaitingSubscription();
        await _harness.Manager.ActivateForOrderAsync(order);

        var card = Card("card-new", initialOrderId: OrderId, lastUsed: _harness.Now);
        _harness.StoredCards.Add(card);
        await Handler().Handle(new StoredPaymentMethodChangedEvent([new GenericChangedEntry<StoredPaymentMethod>(card, EntryState.Added)]));

        var saved = _harness.GetSubscription(subscription.Id);
        saved.Status.Should().Be(SubscriptionStatus.Active);
        saved.StoredPaymentMethodId.Should().Be("card-new");
    }

    [Fact]
    public async Task SavedCardChargedAfterTheOrderWasProcessed_ActivatesTheWaitingSubscription()
    {
        var order = PaidOrder();
        _harness.AddOrder(order);
        var subscription = WaitingSubscription();
        var before = Card("card-chosen", lastUsed: _harness.Now.AddMonths(-1));
        var after = Card("card-chosen", lastUsed: _harness.Now.AddMinutes(1));
        _harness.StoredCards.Add(after);

        await Handler().Handle(new StoredPaymentMethodChangedEvent([new GenericChangedEntry<StoredPaymentMethod>(after, before, EntryState.Modified)]));

        var saved = _harness.GetSubscription(subscription.Id);
        saved.Status.Should().Be(SubscriptionStatus.Active);
        saved.StoredPaymentMethodId.Should().Be("card-chosen");
    }

    [Fact]
    public async Task CardChangedWithoutBeingCharged_ActivatesNothing()
    {
        var order = PaidOrder();
        _harness.AddOrder(order);
        var subscription = WaitingSubscription();
        var card = Card("card-chosen", lastUsed: _harness.Now.AddMinutes(1));
        _harness.StoredCards.Add(card);

        // E.g. the customer made it the default card.
        await Handler().Handle(new StoredPaymentMethodChangedEvent([new GenericChangedEntry<StoredPaymentMethod>(card, card, EntryState.Modified)]));

        _harness.GetSubscription(subscription.Id).Status.Should().Be(SubscriptionStatus.PendingActivation);
    }

    private StoredPaymentMethodChangedEventHandler Handler()
    {
        return new StoredPaymentMethodChangedEventHandler(
            _harness.Manager,
            _harness.SubscriptionSearchServiceMock.Object,
            _harness.CustomerOrderServiceMock.Object,
            NullLogger<StoredPaymentMethodChangedEventHandler>.Instance);
    }

    private CustomerOrder PaidOrder()
    {
        return new CustomerOrder
        {
            Id = OrderId,
            Number = "CO-1",
            StoreId = RenewalTestHarness.StoreId,
            CustomerId = CustomerId,
            CreatedDate = _harness.Now,
            InPayments =
            [
                new PaymentIn
                {
                    Id = "payment-1",
                    GatewayCode = _harness.PaymentMethod.Code,
                    PaymentStatus = PaymentStatus.Authorized,
                    Status = nameof(PaymentStatus.Authorized),
                },
            ],
        };
    }

    private Subscription WaitingSubscription(Action<Subscription> configure = null)
    {
        return _harness.AddSubscription(CustomerId, _harness.Now.AddMonths(1), x =>
        {
            x.InitialOrderId = OrderId;
            x.Status = SubscriptionStatus.PendingActivation;
            x.StoredPaymentMethodId = null;
            configure?.Invoke(x);
        });
    }

    private StoredPaymentMethod Card(string id, string initialOrderId = null, bool isDefault = false, DateTime? lastUsed = null)
    {
        return new StoredPaymentMethod
        {
            Id = id,
            StoreId = RenewalTestHarness.StoreId,
            CustomerId = CustomerId,
            PaymentMethodCode = _harness.PaymentMethod.Code,
            InitialOrderId = initialOrderId,
            IsDefault = isDefault,
            LastUsedDate = lastUsed,
            Status = StoredPaymentMethodStatus.Active,
        };
    }
}
