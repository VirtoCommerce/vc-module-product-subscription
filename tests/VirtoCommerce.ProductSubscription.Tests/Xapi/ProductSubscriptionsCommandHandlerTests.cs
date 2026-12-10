using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using Moq;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Notifications;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Xapi.Commands;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Xapi;

/// <summary>Pausing, cancelling or skipping the products of one delivery is one call and one email listing them all.</summary>
[Trait("Category", "Unit")]
public class ProductSubscriptionsCommandHandlerTests
{
    private const string StoreId = "store";
    private const string UserId = "user";

    private readonly Mock<ISubscriptionService> _subscriptionService = new();
    private readonly Mock<ISubscriptionManager> _manager = new();
    private readonly Mock<ISubscriptionCustomerActionsService> _actions = new();
    private readonly Mock<ISubscriptionNotificationService> _notifications = new();
    private readonly List<Subscription> _subscriptions =
    [
        new() { Id = "a", StoreId = StoreId, CustomerId = UserId, Status = SubscriptionStatus.Active, NextOrderDate = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc) },
        new() { Id = "b", StoreId = StoreId, CustomerId = UserId, Status = SubscriptionStatus.Active, NextOrderDate = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc) },
    ];

    public ProductSubscriptionsCommandHandlerTests()
    {
        _subscriptionService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((IList<string> ids, string _, bool _) => _subscriptions.Where(x => ids.Contains(x.Id)).ToList());
        _manager.Setup(x => x.PauseAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>())).ReturnsAsync((string id, DateTime? _, bool _, bool _) => Find(id));
        _manager.Setup(x => x.CancelAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<bool>())).ReturnsAsync((string id, string _, bool _, bool _) => Find(id));
        _manager.Setup(x => x.SkipNextAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>())).ReturnsAsync((string id, DateTime? _, bool _) => Find(id));
        _actions.Setup(x => x.GetAsync(StoreId)).ReturnsAsync(new SubscriptionCustomerActions { CanPause = true, CanSkip = true });
    }

    private Subscription Find(string id) => _subscriptions.Single(x => x.Id == id);

    private ProductSubscriptionsCommandHandler Handler() => new(_subscriptionService.Object, _manager.Object, _actions.Object, _notifications.Object);

    [Fact]
    public async Task Pause_PausesEachWithoutItsOwnEmail_AndSendsOneEmailForAll()
    {
        var result = await Handler().Handle(new PauseProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        result.Select(x => x.Id).Should().Equal("a", "b");
        _manager.Verify(x => x.PauseAsync(It.IsAny<string>(), null, false, false), Times.Exactly(2));
        _notifications.Verify(x => x.SendAsync<SubscriptionPausedEmailNotification>(
            It.Is<IList<Subscription>>(s => s.Count == 2), null, null), Times.Once);
    }

    [Fact]
    public async Task Cancel_IsTheCustomers_AndSendsOneEmailForAll()
    {
        await Handler().Handle(new CancelProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        _manager.Verify(x => x.CancelAsync(It.IsAny<string>(), null, false, false), Times.Exactly(2));
        _notifications.Verify(x => x.SendAsync<SubscriptionCancelledEmailNotification>(
            It.Is<IList<Subscription>>(s => s.Count == 2), null, null), Times.Once);
    }

    [Fact]
    public async Task Pause_WithOneAlreadyPaused_PausesNone_AndSendsNoEmail()
    {
        _subscriptions[1].Status = SubscriptionStatus.Paused;

        var act = () => Handler().Handle(new PauseProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        (await act.Should().ThrowAsync<ExecutionError>()).Which.Code.Should().Be("SUBSCRIPTION_ERROR");
        _manager.Verify(x => x.PauseAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
        _notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Cancel_WithOneAlreadyCancelled_ReturnsBoth_ButEmailsOnlyTheOneCancelledNow()
    {
        _subscriptions[1].Status = SubscriptionStatus.Cancelled;

        var result = await Handler().Handle(new CancelProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        result.Select(x => x.Id).Should().Equal("a", "b");
        _notifications.Verify(x => x.SendAsync<SubscriptionCancelledEmailNotification>(
            It.Is<IList<Subscription>>(s => s.Count == 1 && s[0].Id == "a"), null, null), Times.Once);
    }

    [Fact]
    public async Task Cancel_OfOnlyCancelledSubscriptions_SendsNoEmail()
    {
        _subscriptions.ForEach(x => x.Status = SubscriptionStatus.Cancelled);

        await Handler().Handle(new CancelProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        _notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Skip_SendsOneEmailWithTheSkippedDate()
    {
        Action<DeliverySkippedEmailNotification> configure = null;
        _notifications
            .Setup(x => x.SendAsync(It.IsAny<IList<Subscription>>(), null, It.IsAny<Action<DeliverySkippedEmailNotification>>()))
            .Callback((IList<Subscription> _, Renewal _, Action<DeliverySkippedEmailNotification> c) => configure = c);

        await Handler().Handle(new SkipProductSubscriptionsCommand
        {
            UserId = UserId,
            Items = [new() { SubscriptionId = "a" }, new() { SubscriptionId = "b" }],
        }, CancellationToken.None);

        _manager.Verify(x => x.SkipNextAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), false), Times.Exactly(2));
        var email = new DeliverySkippedEmailNotification();
        configure!(email);
        email.SkippedDate.Should().Be(new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Skip_WithOneStaleDelivery_SkipsNone_AndSaysWhy()
    {
        var shown = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        // "b" was skipped in another tab: its next delivery is a month later.
        _subscriptions[1].NextOrderDate = shown.AddMonths(1);
        _subscriptions[1].SkipCount = 1;
        _subscriptions[1].AnchorDay = shown.Day;

        var act = () => Handler().Handle(new SkipProductSubscriptionsCommand
        {
            UserId = UserId,
            Items = [new() { SubscriptionId = "a", ExpectedNextOrderDate = shown }, new() { SubscriptionId = "b", ExpectedNextOrderDate = shown }],
        }, CancellationToken.None);

        var error = (await act.Should().ThrowAsync<ExecutionError>()).Which;
        error.Code.Should().Be("SUBSCRIPTION_ERROR");
        error.Data["reason"].Should().Be(SubscriptionErrorReasons.DeliveryAlreadySkipped);
        _manager.Verify(x => x.SkipNextAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>()), Times.Never);
        _notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AnotherCustomersSubscription_ChangesNothing()
    {
        _subscriptions[1].CustomerId = "someone-else";

        var act = () => Handler().Handle(new PauseProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        await act.Should().ThrowAsync<Exception>();
        _manager.Verify(x => x.PauseAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
        _notifications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ActionTheStoreTurnedOff_ChangesNothing()
    {
        _actions.Setup(x => x.GetAsync(StoreId)).ReturnsAsync(new SubscriptionCustomerActions { CanPause = false });

        var act = () => Handler().Handle(new PauseProductSubscriptionsCommand { UserId = UserId, SubscriptionIds = ["a", "b"] }, CancellationToken.None);

        (await act.Should().ThrowAsync<ExecutionError>()).Which.Code.Should().Be("SUBSCRIPTION_ACTION_DISABLED");
        _manager.Verify(x => x.PauseAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
    }
}
