using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using FluentValidation;
using Moq;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Data.Validators;
using VirtoCommerce.XCart.Core.Validators;
using Xunit;
using CartAggregate = VirtoCommerce.XCart.Core.CartAggregate;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Validators;

/// <summary>
/// The server refuses an order with subscription lines when the customer didn't accept the subscription terms, whatever
/// client places it; the cart itself never shows this as an error.
/// </summary>
[Trait("Category", "Unit")]
public class SubscriptionTermsCartValidatorTests
{
    private const string OrderCreate = "orderCreate";

    private readonly Mock<ISubscriptionCartItemSearchService> _choices = new();
    private readonly Mock<IPaymentConsentSearchService> _consents = new();
    private readonly Mock<ISubscriptionTermsService> _terms = new();
    private PaymentConsentSearchCriteria _consentCriteria;

    public SubscriptionTermsCartValidatorTests()
    {
        _terms.Setup(x => x.GetTermsAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new SubscriptionTerms { Version = "v2", Hash = "hash-v2", Text = "Terms" });
    }

    [Fact]
    public async Task SubscribedLineWithoutConsent_RefusesTheOrder()
    {
        SetupChoice("line-1");
        SetupConsents(0);

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), OrderCreate);

        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.ErrorCode);
        _consentCriteria.RelatedObjectType.Should().Be("ShoppingCartCheckout");
        _consentCriteria.RelatedObjectId.Should().Be("checkout-1");
        _consentCriteria.CustomerId.Should().Be("customer-1");
    }

    [Fact]
    public async Task SubscribedLineWithConsent_PlacesTheOrder()
    {
        SetupChoice("line-1");
        SetupConsents(1);

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), OrderCreate);

        result.Errors.Should().BeEmpty();
    }

    // VCST-6993: xOrder gives the cart a new CheckoutId after each order, so a consent for an earlier checkout doesn't pass
    [Fact]
    public async Task ConsentForAnEarlierCheckout_RefusesTheOrder()
    {
        SetupChoice("line-1");
        SetupConsents(1, checkoutId: "checkout-earlier");

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), OrderCreate);

        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.ErrorCode);
    }

    // VCST-6863: the storefront tells "the terms changed, accept the new ones" apart from "accept the terms".
    [Fact]
    public async Task ConsentToTermsThatHaveSinceChanged_RefusesTheOrderAsTermsChanged()
    {
        SetupChoice("line-1");
        SetupConsents(1, termsHash: "hash-v1");

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), OrderCreate);

        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.TermsChangedErrorCode);
    }

    // VCST-6863: a consent given right after a refusal counts at once; nothing of the refusal is kept.
    [Fact]
    public async Task AConsentGivenAfterARefusal_PlacesTheOrder()
    {
        SetupChoice("line-1");
        SetupConsents(0);
        var cart = Cart(new LineItem { Id = "line-1" });
        var validator = new SubscriptionTermsCartValidator(_choices.Object, _consents.Object, _terms.Object);

        var refused = await Validate(validator, cart, OrderCreate);
        SetupConsents(1);
        var accepted = await Validate(validator, cart, OrderCreate);

        refused.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.ErrorCode);
        accepted.Errors.Should().BeEmpty();
    }

    // VCST-6995: the terms are per language; the consent records the hash of the text the customer read.
    [Fact]
    public async Task ConsentToTheTextInTheOrderLanguage_PlacesTheOrder()
    {
        SetupLanguageTerms();
        SetupChoice("line-1");
        SetupConsents(1, termsHash: "hash-pt-BR");

        var result = await Validate(Cart(new LineItem { Id = "line-1" }, languageCode: "pt-BR"), OrderCreate);

        result.Errors.Should().BeEmpty();
        _terms.Verify(x => x.GetTermsAsync("store-1", "pt-BR"), Times.Once);
    }

    [Fact]
    public async Task ConsentToTheCurrentTextInAnotherStoreLanguage_PlacesTheOrder()
    {
        SetupLanguageTerms();
        SetupChoice("line-1");
        SetupConsents(1, termsHash: "hash-en-US");

        var result = await Validate(Cart(new LineItem { Id = "line-1" }, languageCode: "pt-BR"), OrderCreate);

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task ConsentToAnOldTextOfTheOrderLanguage_RefusesTheOrder()
    {
        SetupLanguageTerms();
        SetupChoice("line-1");
        SetupConsents(1, termsHash: "hash-pt-BR-old");

        var result = await Validate(Cart(new LineItem { Id = "line-1" }, languageCode: "pt-BR"), OrderCreate);

        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.TermsChangedErrorCode);
    }

    [Fact]
    public async Task RevokedConsent_RefusesTheOrder()
    {
        SetupChoice("line-1");
        SetupConsents(1, revoked: true);

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), OrderCreate);

        result.Errors.Should().ContainSingle().Which.ErrorCode.Should().Be(SubscriptionTermsCartValidator.ErrorCode);
    }

    [Fact]
    public async Task SubscribedLineNotOrdered_NeedsNoConsent()
    {
        SetupChoice("line-later");
        SetupConsents(0);

        var result = await Validate(Cart(new LineItem { Id = "line-1" }, new LineItem { Id = "line-later", SelectedForCheckout = false }), OrderCreate);

        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public async Task TheCartItself_NeverShowsTheError()
    {
        SetupChoice("line-1");
        SetupConsents(0);

        var result = await Validate(Cart(new LineItem { Id = "line-1" }), "default");

        result.Errors.Should().BeEmpty();
        _choices.Verify(x => x.SearchAsync(It.IsAny<SubscriptionCartItemSearchCriteria>(), It.IsAny<bool>()), Times.Never);
    }

    private Task<FluentValidation.Results.ValidationResult> Validate(ShoppingCart cart, string ruleSet)
    {
        return Validate(new SubscriptionTermsCartValidator(_choices.Object, _consents.Object, _terms.Object), cart, ruleSet);
    }

    private static Task<FluentValidation.Results.ValidationResult> Validate(SubscriptionTermsCartValidator validator, ShoppingCart cart, string ruleSet)
    {
        var context = new CartValidationContext { CartAggregate = new TestCartAggregate(cart) };
        return validator.ValidateAsync(context, options => options.IncludeRuleSets(ruleSet));
    }

    private void SetupChoice(string lineItemId)
    {
        _choices
            .Setup(x => x.SearchAsync(It.IsAny<SubscriptionCartItemSearchCriteria>(), It.IsAny<bool>()))
            .ReturnsAsync((SubscriptionCartItemSearchCriteria criteria, bool _) => new SubscriptionCartItemSearchResult
            {
                TotalCount = 1,
                Results = criteria.Skip == 0 ? [new SubscriptionCartItem { Id = "choice-1", CartId = "cart-1", LineItemId = lineItemId }] : [],
            });
    }

    /// <summary>The customer's consents, each given for <paramref name="checkoutId"/>; the search filters by checkout.</summary>
    private void SetupConsents(int count, string checkoutId = "checkout-1", string termsHash = "hash-v2", bool revoked = false)
    {
        var consents = Enumerable.Range(1, count)
            .Select(i => new PaymentConsent { Id = $"consent-{i}", ObjectId = checkoutId, TermsHash = termsHash, RevokedDate = revoked ? System.DateTime.UtcNow : null })
            .ToList();
        _consents
            .Setup(x => x.SearchAsync(It.IsAny<PaymentConsentSearchCriteria>(), It.IsAny<bool>()))
            .Callback((PaymentConsentSearchCriteria criteria, bool _) => _consentCriteria = criteria)
            .ReturnsAsync((PaymentConsentSearchCriteria criteria, bool _) =>
            {
                var found = consents.Where(x => x.ObjectId == criteria.RelatedObjectId).ToList();
                return new PaymentConsentSearchResult { TotalCount = found.Count, Results = found };
            });
    }

    private static ShoppingCart Cart(params LineItem[] lines) => Cart(lines, languageCode: null);

    private static ShoppingCart Cart(LineItem line, string languageCode) => Cart([line], languageCode);

    private static ShoppingCart Cart(LineItem[] lines, string languageCode)
    {
        return new ShoppingCart
        {
            Id = "cart-1",
            CheckoutId = "checkout-1",
            CustomerId = "customer-1",
            StoreId = "store-1",
            LanguageCode = languageCode,
            Items = lines.ToList(),
        };
    }

    /// <summary>The store has its terms in en-US (default) and pt-BR, each with its own hash.</summary>
    private void SetupLanguageTerms()
    {
        _terms.Setup(x => x.GetTermsAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string _, string languageCode) => languageCode == "pt-BR"
                ? new SubscriptionTerms { Version = "v2", Hash = "hash-pt-BR", Text = "Termos" }
                : new SubscriptionTerms { Version = "v2", Hash = "hash-en-US", Text = "Terms" });
        _terms.Setup(x => x.GetTermsInAllLanguagesAsync(It.IsAny<string>()))
            .ReturnsAsync([
                new SubscriptionTerms { Version = "v2", Hash = "hash-en-US", Text = "Terms" },
                new SubscriptionTerms { Version = "v2", Hash = "hash-pt-BR", Text = "Termos" },
            ]);
    }

    private sealed class TestCartAggregate : CartAggregate
    {
        public TestCartAggregate(ShoppingCart cart)
            : base(null, null, null, null, null, null, null, null, null, null, null, null)
        {
            Cart = cart;
        }
    }
}
