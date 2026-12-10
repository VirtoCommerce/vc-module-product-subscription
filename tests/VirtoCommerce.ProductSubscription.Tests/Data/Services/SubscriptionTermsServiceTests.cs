using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using VirtoCommerce.Platform.Core.DynamicProperties;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Data.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Services;

public class SubscriptionTermsServiceTests
{
    private const string SettingText = "Setting terms";

    [Fact]
    public async Task Default_terms_are_markdown_paragraphs_with_bold_lead_ins()
    {
        var storeService = new Mock<IStoreService>();
        var service = new SubscriptionTermsService(storeService.Object);

        var terms = await service.GetTermsAsync("unknown-store");

        terms.Text.Should().Be(ModuleConstants.Settings.DefaultTermsText);
        terms.Text.Split("\n\n").Should().HaveCount(3)
            .And.SatisfyRespectively(
                x => x.Should().StartWith("**Automatic renewal.**"),
                x => x.Should().StartWith("**Changes and cancellation.**"),
                x => x.Should().StartWith("**Price changes.**"));
        terms.Version.Should().Be("2026-11");
        terms.Hash.Should().Be(SubscriptionTermsService.ComputeHash(terms.Text));
    }

    [Theory]
    [InlineData("pt-BR", "Termos BR")]
    [InlineData("pt-pt", "Termos PT")]
    [InlineData("en-US", "English terms")]
    public async Task A_language_with_its_own_text_gets_that_text(string languageCode, string expected)
    {
        var service = Service(Store(("en-US", "English terms"), ("pt-BR", "Termos BR"), ("pt-PT", "Termos PT")));

        var terms = await service.GetTermsAsync("store-1", languageCode);

        terms.Text.Should().Be(expected);
        terms.Hash.Should().Be(SubscriptionTermsService.ComputeHash(expected));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("pt-BR")]
    [InlineData(null)]
    public async Task A_language_without_its_own_text_gets_the_default_language_text(string languageCode)
    {
        var service = Service(Store(("en-US", "English terms"), ("pt-BR", "  ")));

        var terms = await service.GetTermsAsync("store-1", languageCode);

        terms.Text.Should().Be("English terms");
    }

    [Fact]
    public async Task Without_any_language_text_the_setting_is_used()
    {
        var service = Service(Store(("pt-BR", "Termos BR")));

        (await service.GetTermsAsync("store-1", "de-DE")).Text.Should().Be(SettingText);
        (await service.GetTermsAsync("store-1", "pt-BR")).Text.Should().Be("Termos BR");
    }

    [Fact]
    public async Task A_store_without_the_property_keeps_the_setting_text()
    {
        var store = Store();
        store.DynamicProperties = null;
        var service = Service(store);

        var terms = await service.GetTermsAsync("store-1", "pt-BR");

        terms.Text.Should().Be(SettingText);
        terms.Hash.Should().Be(SubscriptionTermsService.ComputeHash(SettingText));
    }

    [Fact]
    public async Task All_languages_list_each_distinct_text_once()
    {
        var service = Service(Store(("en-US", "English terms"), ("pt-BR", "Termos BR")));

        var terms = await service.GetTermsInAllLanguagesAsync("store-1");

        // en-US and pt-PT (no text of its own) and the no-language fallback all show the English text.
        terms.Select(x => x.Text).Should().BeEquivalentTo("English terms", "Termos BR");
    }

    private static SubscriptionTermsService Service(Store store)
    {
        var storeService = new Mock<IStoreService>();
        storeService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((IList<string> ids, string _, bool _) => ids.Contains(store.Id) ? [store] : []);
        return new SubscriptionTermsService(storeService.Object);
    }

    private static Store Store(params (string Locale, string Text)[] texts)
    {
        return new Store
        {
            Id = "store-1",
            DefaultLanguage = "en-US",
            Languages = ["en-US", "pt-BR", "pt-PT"],
            Settings =
            [
                new ObjectSettingEntry { Name = ModuleConstants.Settings.Store.TermsText.Name, Value = SettingText },
            ],
            DynamicProperties =
            [
                new DynamicObjectProperty
                {
                    Id = ModuleConstants.DynamicProperties.TermsText.Id,
                    Name = ModuleConstants.DynamicProperties.TermsText.Name,
                    IsMultilingual = true,
                    Values = texts.Select(x => new DynamicPropertyObjectValue { Locale = x.Locale, Value = x.Text }).ToList(),
                },
            ],
        };
    }
}
