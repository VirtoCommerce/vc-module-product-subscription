using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VirtoCommerce.CatalogModule.Core.Services;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Data.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Services;

/// <summary>The cart shows the renewal date of the offer, so it has to be the date the subscription will get.</summary>
[Trait("Category", "Unit")]
public class SubscriptionOfferCommonDateTests
{
    private const string StoreId = "store-1";
    private const string ProductId = "product-1";

    [Fact]
    public async Task Offer_OfAPlanWithACommonDate_HasTheDateASubscriptionOrderedNowGets()
    {
        var plan = Plan();
        plan.RenewalMonth = 1;
        plan.RenewalDay = 1;
        plan.MinTermDays = 90;
        var before = DateTime.UtcNow;

        var offer = await GetOfferAsync(plan);

        // Two values only when the test runs across midnight.
        offer.CommonRenewalDate.Should().BeOneOf(
            SubscriptionSchedule.NextCommonDate(before, 1, 1, 90),
            SubscriptionSchedule.NextCommonDate(DateTime.UtcNow, 1, 1, 90));
    }

    [Fact]
    public async Task Offer_OfAPlanWithoutACommonDate_HasNone()
    {
        var offer = await GetOfferAsync(Plan());

        offer.CommonRenewalDate.Should().BeNull();
    }

    private static SubscriptionPlan Plan()
    {
        return new SubscriptionPlan
        {
            Id = "plan-1",
            Name = "Membership",
            StoreId = StoreId,
            IsActive = true,
            ProductIds = [ProductId],
            Intervals = [new SubscriptionPlanInterval { Unit = SubscriptionIntervalUnit.Year, Count = 1, IsDefault = true }],
        };
    }

    private static async Task<SubscriptionOffer> GetOfferAsync(SubscriptionPlan plan)
    {
        var enabled = ModuleConstants.Settings.Store.Enabled;
        var store = new Store
        {
            Id = StoreId,
            Settings = [new ObjectSettingEntry(enabled) { Value = true }],
        };
        var stores = new Mock<IStoreService>();
        stores.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync([store]);

        var plans = new Mock<ISubscriptionPlanSearchService>();
        plans.Setup(x => x.SearchAsync(It.IsAny<SubscriptionPlanSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync(new SubscriptionPlanSearchResult { TotalCount = 1, Results = [plan] });

        var items = new Mock<IItemService>();
        items.Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync([]);

        var offers = await new SubscriptionOfferService(plans.Object, items.Object, stores.Object).GetOffersAsync(StoreId, [ProductId]);
        return offers[ProductId];
    }
}
