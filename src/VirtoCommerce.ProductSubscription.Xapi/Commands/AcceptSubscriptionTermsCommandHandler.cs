using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.CartModule.Core.Services;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.Platform.Caching;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Xapi.Queries;
using CartAggregate = VirtoCommerce.XCart.Core.CartAggregate;

namespace VirtoCommerce.ProductSubscription.Xapi.Commands;

public class AcceptSubscriptionTermsCommandHandler(
    IShoppingCartService cartService,
    ISubscriptionTermsService termsService,
    IPaymentConsentService consentService,
    IHttpContextAccessor httpContextAccessor)
    : IRequestHandler<AcceptSubscriptionTermsCommand, string>
{
    public virtual Task<string> Handle(AcceptSubscriptionTermsCommand request, CancellationToken cancellationToken) => CommandErrors.Run(async () =>
    {
        var cart = await cartService.GetNoCloneAsync(request.CartId) ?? throw new SubscriptionOperationException("Cart not found.");
        AccessGuard.EnsureOwner(request.UserId, cart.CustomerId);

        // The text in the language the customer read: its hash is what the consent records and the order is checked against.
        var cultureName = string.IsNullOrEmpty(request.CultureName) ? cart.LanguageCode : request.CultureName;
        var terms = await termsService.GetTermsAsync(cart.StoreId, cultureName);
        if (terms.Version != request.TermsVersion || terms.Hash != request.TermsHash)
        {
            throw new SubscriptionOperationException("The subscription terms have changed. Please review them again.", SubscriptionErrorReasons.TermsChanged);
        }

        var httpContext = httpContextAccessor.HttpContext;
        var consent = AbstractTypeFactory<PaymentConsent>.TryCreateInstance();
        consent.StoreId = cart.StoreId;
        consent.CustomerId = request.UserId;
        consent.Purpose = ModuleConstants.ConsentPurpose;
        consent.TermsVersion = terms.Version;
        consent.TermsText = terms.Text;
        consent.TermsHash = terms.Hash;
        consent.Channel = "storefront";
        consent.IpAddress = httpContext?.Connection.RemoteIpAddress?.ToString();
        consent.UserAgent = httpContext?.Request.Headers.UserAgent.ToString();
        consent.AcceptedDate = DateTime.UtcNow;
        consent.ObjectType = ModuleConstants.ConsentObjectType;
        consent.ObjectId = GetCheckoutId(cart);

        await consentService.SaveChangesAsync([consent]);
        TouchCart(cart);

        return consent.Id;
    });

    /// <summary>
    /// Expires xCart's cached cart. The cached cart keeps the result of its last order validation, so an order refused
    /// for a missing or outdated consent would be refused again, until the cache expires, after the customer accepts the
    /// terms. The cart itself isn't saved: saving a copy loaded earlier would undo a change made to it in the meantime.
    /// </summary>
    protected virtual void TouchCart(ShoppingCart cart)
    {
        GenericCachingRegion<CartAggregate>.ExpireTokenForKey(cart.Id);
    }

    /// <summary>The checkout the consent is given for (<see cref="ModuleConstants.ConsentObjectType"/>).</summary>
    protected static string GetCheckoutId(ShoppingCart cart)
    {
        return string.IsNullOrEmpty(cart.CheckoutId) ? cart.Id : cart.CheckoutId;
    }
}
