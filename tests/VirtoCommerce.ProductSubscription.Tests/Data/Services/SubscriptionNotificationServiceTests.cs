using System;
using System.Globalization;
using FluentAssertions;
using VirtoCommerce.ProductSubscription.Core.Notifications;
using VirtoCommerce.ProductSubscription.Data.Services;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Data.Services;

public class SubscriptionNotificationServiceTests
{
    [Theory]
    [InlineData("en-US", "November 20, 2026")]
    [InlineData("de-DE", "20. November 2026")]
    [InlineData("ru-RU", "20 ноября 2026")]
    [InlineData("ja-JP", "2026年11月20日")]
    public void Dates_are_long_dates_without_the_weekday(string culture, string expected)
    {
        var text = TestService.Format(new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc), CultureInfo.GetCultureInfo(culture), TimeZoneInfo.Utc);

        text.Should().StartWith(expected);
        text.Should().NotContainAny("Friday", "Freitag", "пятница", "金曜日");
    }

    [Fact]
    public void Dates_fall_on_the_store_time_zone_day()
    {
        var tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");

        TestService.Format(new DateTime(2026, 11, 20, 20, 0, 0, DateTimeKind.Utc), CultureInfo.GetCultureInfo("en-US"), tokyo)
            .Should().Be("November 21, 2026");
    }

    [Theory]
    [InlineData("en-US", "December 9, 2026 9:00 AM")]
    [InlineData("de-DE", "9. Dezember 2026 09:00")]
    public void Deadlines_are_the_long_date_and_the_short_time_in_the_store_time_zone(string culture, string expected)
    {
        var berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

        TestService.FormatWithTime(new DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc), CultureInfo.GetCultureInfo(culture), berlin)
            .Replace('\u202F', ' ')
            .Should().Be(expected);
    }

    [Fact]
    public void A_missing_deadline_is_empty()
    {
        TestService.FormatWithTime(null, CultureInfo.GetCultureInfo("en-US"), TimeZoneInfo.Utc).Should().BeEmpty();
    }

    [Fact]
    public void A_product_link_opens_the_product_page_by_id()
    {
        TestService.ProductUrl("https://shop.example.com/", "p 1").Should().Be("https://shop.example.com/product/p%201");
        TestService.ProductUrl("https://shop.example.com/", null).Should().BeEmpty();
    }

    [Theory]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt")]
    [InlineData("pt", "pt")]
    [InlineData("nb-NO", "no")]
    [InlineData("de-DE", "de")]
    [InlineData("xx-XX", "en")]
    public void Brazilian_portuguese_has_its_own_texts_and_other_cultures_use_their_language(string culture, string expected)
    {
        SubscriptionEmailTexts.GetLanguage(culture).Should().Be(expected);
    }

    [Fact]
    public void Portuguese_texts_differ_between_portugal_and_brazil()
    {
        SubscriptionEmailTexts.Frequency("pt-PT", VirtoCommerce.ProductSubscription.Core.Models.SubscriptionIntervalUnit.Week, 2).Should().Be("De 2 em 2 semanas");
        SubscriptionEmailTexts.Frequency("pt-BR", VirtoCommerce.ProductSubscription.Core.Models.SubscriptionIntervalUnit.Week, 2).Should().Be("A cada 2 semanas");
        SubscriptionEmailTexts.Footer("pt-PT", "Loja").LinkText.Should().Be("página de subscrições");
        SubscriptionEmailTexts.Footer("pt-BR", "Loja").LinkText.Should().Be("página de assinaturas");
    }

    private sealed class TestService() : SubscriptionNotificationService(null, null, null, null, null, null, null)
    {
        public static string Format(DateTime date, CultureInfo culture, TimeZoneInfo timeZone)
        {
            return new TestService().FormatDate(date, culture, timeZone);
        }

        public static string ProductUrl(string storeUrl, string productId)
        {
            return new TestService().GetProductUrl(storeUrl, productId);
        }

        public static string FormatWithTime(DateTime? date, CultureInfo culture, TimeZoneInfo timeZone)
        {
            return new TestService().FormatDateTime(date, culture, timeZone);
        }
    }
}
