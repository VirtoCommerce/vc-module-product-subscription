using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.XCart.Core.Models;
using VirtoCommerce.XCart.Core.Validators;
using XCartModuleConstants = VirtoCommerce.XCart.Core.ModuleConstants;

namespace VirtoCommerce.ProductSubscription.Data.Validators;

/// <summary>
/// An order with subscription lines needs the customer's consent to the subscription terms (US auto-renewal rules). The
/// storefront keeps Place order closed until the terms are accepted; this check makes the server refuse such an order
/// too, whatever client places it. It runs only when an order is created (xCart's "orderCreate" rule set), so the cart
/// itself never shows it as an error.
/// </summary>
public class SubscriptionTermsCartValidator : AbstractValidator<CartValidationContext>, ICartValidator<CartValidationContext>
{
    public const string ErrorCode = "SUBSCRIPTION_TERMS_NOT_ACCEPTED";

    /// <summary>
    /// The customer accepted the terms for this checkout, but the store has changed them since: the storefront shows the
    /// new text and asks for consent again.
    /// </summary>
    public const string TermsChangedErrorCode = "SUBSCRIPTION_TERMS_CHANGED";

    private readonly ISubscriptionCartItemSearchService _cartItemSearchService;
    private readonly IPaymentConsentSearchService _consentSearchService;
    private readonly ISubscriptionTermsService _termsService;

    public SubscriptionTermsCartValidator(
        ISubscriptionCartItemSearchService cartItemSearchService,
        IPaymentConsentSearchService consentSearchService,
        ISubscriptionTermsService termsService)
    {
        _cartItemSearchService = cartItemSearchService;
        _consentSearchService = consentSearchService;
        _termsService = termsService;

        RuleSet(XCartModuleConstants.ValidationRuleSets.OrderCreate, () =>
            RuleFor(x => x).CustomAsync(ValidateConsentAsync));
    }

    public int Order => 0;

    protected virtual async Task ValidateConsentAsync(CartValidationContext cartContext, ValidationContext<CartValidationContext> context, CancellationToken cancellationToken)
    {
        var cart = cartContext.CartAggregate?.Cart;
        if (string.IsNullOrEmpty(cart?.Id) || !await HasSubscriptionLinesAsync(cart))
        {
            return;
        }

        var consents = await GetActiveConsentsAsync(cart);
        if (consents.Count == 0)
        {
            context.AddFailure(new CartValidationError(cart, "Please accept the subscription terms to place this order.", ErrorCode));
        }
        else if (!await CoversCurrentTermsAsync(cart, consents))
        {
            context.AddFailure(new CartValidationError(cart, "The subscription terms have changed since you accepted them. Please review the new terms and accept them to place this order.", TermsChangedErrorCode));
        }
    }

    protected virtual async Task<bool> HasSubscriptionLinesAsync(ShoppingCart cart)
    {
        var criteria = AbstractTypeFactory<SubscriptionCartItemSearchCriteria>.TryCreateInstance();
        criteria.CartIds = [cart.Id];
        criteria.Take = ModuleConstants.SearchPageSize;
        var choices = await _cartItemSearchService.SearchAllNoCloneAsync(criteria);
        if (choices.Count == 0)
        {
            return false;
        }

        var orderedLineIds = (cart.Items ?? [])
            .Where(x => x.SelectedForCheckout && !x.IsGift)
            .Select(x => x.Id)
            .ToHashSet();

        return choices.Any(x => orderedLineIds.Contains(x.LineItemId));
    }

    /// <summary>
    /// The consents given for this checkout (the cart's CheckoutId, which xOrder replaces after each order) and not
    /// revoked, whatever terms they cover: a consent from an earlier order doesn't count.
    /// </summary>
    protected virtual async Task<IList<PaymentConsent>> GetActiveConsentsAsync(ShoppingCart cart)
    {
        var criteria = AbstractTypeFactory<PaymentConsentSearchCriteria>.TryCreateInstance();
        criteria.CustomerId = cart.CustomerId;
        criteria.RelatedObjectType = ModuleConstants.ConsentObjectType;
        criteria.RelatedObjectId = string.IsNullOrEmpty(cart.CheckoutId) ? cart.Id : cart.CheckoutId;
        criteria.Purpose = ModuleConstants.ConsentPurpose;
        criteria.Take = ModuleConstants.SearchPageSize;

        var consents = (await _consentSearchService.SearchAsync(criteria))?.Results ?? [];
        return consents.Where(x => x.RevokedDate == null).ToList();
    }

    /// <summary>
    /// Whether one of the checkout's consents is to the store's current terms: a consent to terms that have changed since
    /// doesn't count. The terms are per language, and the consent records the hash of the text the customer read: it counts
    /// when that is the current text in the order's language or in another store language (the storefront language can
    /// differ from the cart's).
    /// </summary>
    protected virtual async Task<bool> CoversCurrentTermsAsync(ShoppingCart cart, IList<PaymentConsent> activeConsents)
    {
        var orderLanguageTerms = await _termsService.GetTermsAsync(cart.StoreId, cart.LanguageCode);
        if (string.IsNullOrEmpty(orderLanguageTerms?.Hash))
        {
            return true;
        }

        if (activeConsents.Any(x => x.TermsHash == orderLanguageTerms.Hash))
        {
            return true;
        }

        var currentHashes = (await _termsService.GetTermsInAllLanguagesAsync(cart.StoreId) ?? [])
            .Select(x => x.Hash)
            .Where(x => !string.IsNullOrEmpty(x))
            .ToHashSet();

        return activeConsents.Any(x => currentHashes.Contains(x.TermsHash));
    }
}
