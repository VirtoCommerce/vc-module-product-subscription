using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using VirtoCommerce.CartModule.Core.Model;
using VirtoCommerce.CartModule.Core.Services;
using VirtoCommerce.PaymentModule.Core.Model.StoredCredentials;
using VirtoCommerce.PaymentModule.Core.Services;
using VirtoCommerce.Platform.Caching;
using VirtoCommerce.ProductSubscription.Core.Exceptions;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Services;
using VirtoCommerce.ProductSubscription.Xapi.Commands;
using Xunit;
using CartAggregate = VirtoCommerce.XCart.Core.CartAggregate;

namespace VirtoCommerce.ProductSubscription.Tests.Xapi;

/// <summary>
/// VCST-6995: the terms are per language. Accepting them records the text, and its hash, in the language the customer
/// read them in; a hash of another language's text, or of an older text, is refused.
/// </summary>
[Trait("Category", "Unit")]
public class AcceptSubscriptionTermsCommandHandlerTests
{
    private static readonly SubscriptionTerms English = new() { Version = "v1", Text = "Terms", Hash = "hash-en-US" };
    private static readonly SubscriptionTerms Brazilian = new() { Version = "v1", Text = "Termos", Hash = "hash-pt-BR" };

    private readonly Mock<IShoppingCartService> _carts = new();
    private readonly Mock<ISubscriptionTermsService> _terms = new();
    private readonly Mock<IPaymentConsentService> _consents = new();
    private readonly List<PaymentConsent> _saved = [];

    public AcceptSubscriptionTermsCommandHandlerTests()
    {
        _carts
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync([new ShoppingCart { Id = "cart-1", CheckoutId = "checkout-1", CustomerId = "customer-1", StoreId = "store-1", LanguageCode = "en-US" }]);
        _terms
            .Setup(x => x.GetTermsAsync("store-1", It.IsAny<string>()))
            .ReturnsAsync((string _, string languageCode) => languageCode == "pt-BR" ? Brazilian : English);
        _consents
            .Setup(x => x.SaveChangesAsync(It.IsAny<IList<PaymentConsent>>()))
            .Callback((IList<PaymentConsent> consents) => _saved.AddRange(consents))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task TermsReadInTheStorefrontLanguage_RecordTheTextOfThatLanguage()
    {
        await Handle(cultureName: "pt-BR", termsHash: "hash-pt-BR");

        var consent = _saved.Should().ContainSingle().Subject;
        consent.TermsText.Should().Be("Termos");
        consent.TermsHash.Should().Be("hash-pt-BR");
        consent.ObjectId.Should().Be("checkout-1");
        _terms.Verify(x => x.GetTermsAsync("store-1", "pt-BR"), Times.Once);
    }

    [Fact]
    public async Task WithoutALanguage_TheCartLanguageIsUsed()
    {
        await Handle(cultureName: null, termsHash: "hash-en-US");

        _saved.Should().ContainSingle().Which.TermsText.Should().Be("Terms");
        _terms.Verify(x => x.GetTermsAsync("store-1", "en-US"), Times.Once);
    }

    [Fact]
    public async Task AHashOfAnotherLanguagesText_IsRefused()
    {
        var act = () => Handle(cultureName: "pt-BR", termsHash: "hash-en-US");

        var error = (await act.Should().ThrowAsync<ExecutionError>().WithMessage("*terms have changed*")).Which;
        error.Data["reason"].Should().Be(SubscriptionErrorReasons.TermsChanged);
        _saved.Should().BeEmpty();
    }

    // VCST-6863: xCart caches the cart with the result of its last order validation. Accepting the terms drops that
    // cached cart, so an order refused for a missing consent is placed right after the customer accepts the terms.
    [Fact]
    public async Task AcceptingTheTerms_DropsTheCachedCartWithItsValidation()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var options = new MemoryCacheEntryOptions();
        options.AddExpirationToken(GenericCachingRegion<CartAggregate>.CreateChangeTokenForKey("cart-1"));
        cache.Set("cart-1-aggregate", "refused for SUBSCRIPTION_TERMS_NOT_ACCEPTED", options);

        await Handle(cultureName: null, termsHash: "hash-en-US");

        cache.TryGetValue("cart-1-aggregate", out _).Should().BeFalse();
    }

    [Fact]
    public async Task RefusedTerms_KeepTheCachedCart()
    {
        var token = GenericCachingRegion<CartAggregate>.CreateChangeTokenForKey("cart-1");

        await FluentActions.Awaiting(() => Handle(cultureName: "pt-BR", termsHash: "hash-en-US")).Should().ThrowAsync<ExecutionError>();

        _saved.Should().BeEmpty();
        token.HasChanged.Should().BeFalse();
    }

    private Task<string> Handle(string cultureName, string termsHash)
    {
        var handler = new AcceptSubscriptionTermsCommandHandler(_carts.Object, _terms.Object, _consents.Object, Mock.Of<IHttpContextAccessor>());
        return handler.Handle(new AcceptSubscriptionTermsCommand
        {
            StoreId = "store-1",
            CartId = "cart-1",
            TermsVersion = "v1",
            TermsHash = termsHash,
            CultureName = cultureName,
            UserId = "customer-1",
        }, CancellationToken.None);
    }
}
