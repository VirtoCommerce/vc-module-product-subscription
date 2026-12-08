using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.DataLoader;
using GraphQL.Types;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.CatalogModule.Core.Model;
using VirtoCommerce.CatalogModule.Core.Services;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.ProductSubscription.Xapi.Schemas;

public class ProductSubscriptionType : ExtendableGraphType<Subscription>
{
    public ProductSubscriptionType()
    {
        Name = "ProductSubscription";
        Description = "A subscribed product delivered on a schedule.";

        Field(x => x.Id);
        Field(x => x.Number);
        Field(x => x.Status).Description("PendingActivation, Active, Paused, PastDue or Cancelled. A string, not an enum: a solution can add its own statuses.");
        Field(x => x.StoreId);
        Field(x => x.ProductId);
        Field(x => x.Sku, nullable: true);
        Field(x => x.ProductName, nullable: true);
        Field(x => x.ImageUrl, nullable: true);
        Field(x => x.Quantity);
        Field<SubscriptionConfigurationType>("configuration")
            .Description("For a configurable product: the options every delivery orders. Null for other products.")
            .Resolve(x => x.Source.Configuration);
        Field(x => x.ConfigurationHash, nullable: true).Description("Fingerprint of the configuration");
        Field(x => x.PlanId, nullable: true);
        Field(x => x.PlanName, nullable: true);
        Field<NonNullGraphType<SubscriptionIntervalUnitEnum>>("intervalUnit").Resolve(x => x.Source.IntervalUnit);
        Field(x => x.IntervalCount);
        Field<NonNullGraphType<StringGraphType>>("intervalLabel").Resolve(x => SubscriptionSchedule.Describe(x.Source.IntervalUnit, x.Source.IntervalCount));
        Field<NonNullGraphType<SubscriptionDiscountTypeEnum>>("discountType").Resolve(x => x.Source.DiscountType);
        Field(x => x.DiscountValue);
        Field<MoneyType>("discountValueMoney")
            .Description("A fixed-amount discount per item as money, in the subscription's currency; null for a percent discount")
            .ResolveAsync(async context => context.Source.DiscountType == SubscriptionDiscountType.FixedAmount
                ? await SubscriptionMoney.ToMoneyAsync(context, context.Source.DiscountValue, context.Source.Currency, context.Source.LanguageCode)
                : null);
        Field(x => x.StartDate);
        Field(x => x.NextOrderDate);
        Field(x => x.PausedUntil, nullable: true);
        Field(x => x.SkipCount);
        Field(x => x.CancelledDate, nullable: true);
        Field(x => x.CancelReason, nullable: true);
        Field(x => x.Currency, nullable: true);
        Field(x => x.ShippingMethodCode, nullable: true);
        Field(x => x.ShippingMethodOption, nullable: true);
        Field(x => x.PaymentMethodCode, nullable: true);
        Field(x => x.StoredPaymentMethodId, nullable: true);
        Field(x => x.InitialOrderId, nullable: true);
        Field(x => x.InitialOrderNumber, nullable: true);
        Field(x => x.LastOrderId, nullable: true);
        Field(x => x.LastOrderNumber, nullable: true);
        Field(x => x.LastOrderDate, nullable: true);
        Field(x => x.OrdersCount);
        Field(x => x.ReferencePrice, nullable: true);
        Field<MoneyType>("referencePriceMoney")
            .Description("ReferencePrice as money, formatted in the subscription's currency")
            .ResolveAsync(async context => await SubscriptionMoney.ToMoneyAsync(context, context.Source.ReferencePrice, context.Source.Currency, context.Source.LanguageCode));
        Field(x => x.CreatedDate);
        Field<SubscriptionAddressType>("shippingAddress").Resolve(x => x.Source.ShippingAddress);

        // The fields below load related records through data loaders: one query per page of subscriptions, not one per subscription.
        Field<NonNullGraphType<SubscriptionQuantityRulesType>>("quantityRules")
            .Description("The product's ordering rules the subscription quantity must follow.")
            .Resolve(ResolveQuantityRules);

        Field<NonNullGraphType<ListGraphType<NonNullGraphType<SubscriptionVariationPropertyType>>>>("variationProperties")
            .Description("For a variation: the properties that tell it from its siblings (Color: Red), in the query's culture. Empty for other products.")
            .Resolve(ResolveVariationProperties);

        Field<VirtoCommerce.XCart.Core.Schemas.SavedPaymentMethodType>("savedPaymentMethod").Resolve(context =>
        {
            if (string.IsNullOrEmpty(context.Source.StoredPaymentMethodId))
            {
                return null;
            }

            return Load(context, "product_subscription_saved_payment_methods", context.Source.StoredPaymentMethodId,
                ids => context.RequestServices.GetRequiredService<IStoredPaymentMethodService>().GetAsync(ids, clone: false));
        });

        Field<RenewalType>("currentRenewal").Resolve(context =>
        {
            if (string.IsNullOrEmpty(context.Source.CurrentRenewalId))
            {
                return null;
            }

            return Load(context, "product_subscription_renewals", context.Source.CurrentRenewalId,
                ids => context.RequestServices.GetRequiredService<IRenewalService>().GetAsync(ids, clone: false));
        });

        Field<NonNullGraphType<ListGraphType<NonNullGraphType<SubscriptionIntervalType>>>>("availableIntervals")
            .Description("Frequencies the customer can switch to")
            .Resolve(ResolveAvailableIntervals);

        // The can* fields combine the subscription's status with the store's "Customer actions" settings, so the storefront
        // shows only what the xAPI will accept. Resume and cancel have no store flag.
        Field<NonNullGraphType<BooleanGraphType>>("canSkip").ResolveAsync(async x =>
            x.Source.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue && (await GetCustomerActionsAsync(x)).CanSkip);
        Field<NonNullGraphType<BooleanGraphType>>("canPause").ResolveAsync(async x =>
            x.Source.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue && (await GetCustomerActionsAsync(x)).CanPause);
        Field<NonNullGraphType<BooleanGraphType>>("canResume").Resolve(x => x.Source.Status == SubscriptionStatus.Paused);
        Field<NonNullGraphType<BooleanGraphType>>("canCancel").Resolve(x => x.Source.Status != SubscriptionStatus.Cancelled);
        Field<NonNullGraphType<BooleanGraphType>>("canOrderNow").ResolveAsync(async x =>
            x.Source.Status == SubscriptionStatus.Active && (await GetCustomerActionsAsync(x)).CanOrderNow);
        Field<NonNullGraphType<BooleanGraphType>>("canChange").Resolve(x => x.Source.Status != SubscriptionStatus.Cancelled);
        Field<NonNullGraphType<BooleanGraphType>>("canChangeFrequency").ResolveAsync(async x =>
            x.Source.Status != SubscriptionStatus.Cancelled && (await GetCustomerActionsAsync(x)).CanChangeFrequency);
        Field<NonNullGraphType<BooleanGraphType>>("canChangePaymentMethod").ResolveAsync(async x =>
            x.Source.Status != SubscriptionStatus.Cancelled && (await GetCustomerActionsAsync(x)).CanChangePaymentMethod);
    }

    private static object ResolveQuantityRules(IResolveFieldContext<Subscription> context)
    {
        if (string.IsNullOrEmpty(context.Source.ProductId))
        {
            return ToQuantityRules(null);
        }

        return LoadProduct(context).Then(ToQuantityRules);
    }

    private static object ResolveVariationProperties(IResolveFieldContext<Subscription> context)
    {
        if (string.IsNullOrEmpty(context.Source.ProductId))
        {
            return Array.Empty<SubscriptionVariationProperty>();
        }

        var cultureName = SubscriptionMoney.GetCultureName(context) ?? context.Source.LanguageCode;
        return LoadProduct(context).Then(product => SubscriptionVariationProperty.FromProduct(product, cultureName));
    }

    /// <summary>The store's customer actions; the store service caches the store, so a page of subscriptions reads it once.</summary>
    protected static Task<SubscriptionCustomerActions> GetCustomerActionsAsync(IResolveFieldContext<Subscription> context)
    {
        return context.RequestServices.GetRequiredService<ISubscriptionCustomerActionsService>().GetAsync(context.Source.StoreId);
    }

    /// <summary>The plan's frequencies, with the subscription's own first when the plan no longer offers it.</summary>
    private static object ResolveAvailableIntervals(IResolveFieldContext<Subscription> context)
    {
        var subscription = context.Source;
        if (string.IsNullOrEmpty(subscription.PlanId))
        {
            return new[] { new SubscriptionPlanInterval { Unit = subscription.IntervalUnit, Count = subscription.IntervalCount, IsDefault = true } };
        }

        return Load(context, "product_subscription_plans", subscription.PlanId,
                ids => context.RequestServices.GetRequiredService<ISubscriptionPlanService>().GetAsync(ids, clone: false))
            .Then(plan =>
            {
                var intervals = plan?.Intervals?.ToList() ?? [];
                if (!intervals.Any(i => i.Unit == subscription.IntervalUnit && i.Count == subscription.IntervalCount))
                {
                    intervals.Insert(0, new SubscriptionPlanInterval { Unit = subscription.IntervalUnit, Count = subscription.IntervalCount });
                }

                return intervals;
            });
    }

    /// <summary>The subscribed product with its properties; quantityRules and variationProperties share one load.</summary>
    private static IDataLoaderResult<CatalogProduct> LoadProduct(IResolveFieldContext<Subscription> context)
    {
        const string responseGroup = nameof(ItemResponseGroup.ItemInfo) + "," + nameof(ItemResponseGroup.ItemProperties);
        return Load(context, "product_subscription_products", context.Source.ProductId,
            ids => context.RequestServices.GetRequiredService<IItemService>().GetAsync(ids, responseGroup, clone: false));
    }

    /// <summary>Loads <paramref name="id"/> with the other ids this request asks for under <paramref name="loaderName"/>, in one call.</summary>
    protected static IDataLoaderResult<T> Load<T>(IResolveFieldContext context, string loaderName, string id, Func<IList<string>, Task<IList<T>>> load)
        where T : Entity
    {
        var accessor = context.RequestServices.GetRequiredService<IDataLoaderContextAccessor>();
        var loader = accessor.Context.GetOrAddBatchLoader<string, T>(loaderName, async ids =>
            (IDictionary<string, T>)(await load(ids.ToList())).GroupBy(x => x.Id).ToDictionary(x => x.Key, x => x.First()));

        return loader.LoadAsync(id);
    }

    protected static SubscriptionQuantityRules ToQuantityRules(CatalogProduct product)
    {
        return new SubscriptionQuantityRules(
            product?.PackSize > 1 ? product.PackSize : 1,
            product?.MinQuantity > 0 ? product.MinQuantity.Value : 1,
            product?.MaxQuantity > 0 ? product.MaxQuantity : null);
    }
}
