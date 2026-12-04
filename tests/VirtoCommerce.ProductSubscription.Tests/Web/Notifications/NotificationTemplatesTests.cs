using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FluentAssertions;
using Scriban;
using Scriban.Parsing;
using Scriban.Runtime;
using VirtoCommerce.ProductSubscription.Core;
using VirtoCommerce.ProductSubscription.Core.Models;
using VirtoCommerce.ProductSubscription.Core.Notifications;
using Xunit;

namespace VirtoCommerce.ProductSubscription.Tests.Web.Notifications;

/// <summary>
/// Every email template (each language) parses as Liquid, the way the Notifications module renders it, and renders
/// with its notification's model without unknown variables.
/// </summary>
public partial class NotificationTemplatesTests
{
    [GeneratedRegex(@"^(?<type>\w+)_(?<part>body|subject)(\.(?<lang>[a-z]{2}(-[A-Za-z]{2})?))?\.(html|txt)$")]
    private static partial Regex FileName();

    public static TheoryData<string> TemplateFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(TemplatesPath).Select(Path.GetFileName).Order())
        {
            data.Add(file);
        }

        return data;
    }

    [Fact]
    public void Every_notification_has_a_body_and_a_subject_in_every_language_of_its_templates()
    {
        var files = Directory.EnumerateFiles(TemplatesPath).Select(Path.GetFileName).ToList();
        var parsed = files.Select(x => FileName().Match(x)).ToList();
        parsed.Should().OnlyContain(x => x.Success, "every file follows {Type}_{body|subject}[.{lang}].{ext}");

        var languages = parsed.Select(x => x.Groups["lang"].Value).Distinct().ToList();
        foreach (var type in parsed.Select(x => x.Groups["type"].Value).Distinct())
        {
            foreach (var language in languages)
            {
                foreach (var part in new[] { "body", "subject" })
                {
                    parsed.Should().Contain(x => x.Groups["type"].Value == type && x.Groups["part"].Value == part && x.Groups["lang"].Value == language,
                        $"{type} needs its {part} in '{(language == "" ? "default" : language)}'");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(TemplateFiles))]
    public async Task Template_parses_as_liquid_and_renders_with_its_model(string fileName)
    {
        var match = FileName().Match(fileName);
        match.Success.Should().BeTrue();

        var notificationType = typeof(SubscriptionEmailNotificationBase).Assembly.GetType(
            $"{typeof(SubscriptionEmailNotificationBase).Namespace}.{match.Groups["type"].Value}");
        notificationType.Should().NotBeNull($"{fileName} belongs to a notification class");

        var template = Template.ParseLiquid(await ReadWithLayoutAsync(fileName));
        template.HasErrors.Should().BeFalse(string.Join("; ", template.Messages));

        var model = CreateModel(notificationType);
        var context = new LiquidTemplateContext
        {
            StrictVariables = true,
            TemplateLoaderLexerOptions = new LexerOptions { Lang = ScriptLang.Liquid, Mode = ScriptMode.Default },
        };
        var scriptObject = new ScriptObject();
        scriptObject.Import(model);
        context.PushGlobal(scriptObject);

        var output = await template.RenderAsync(context);

        output.Should().NotContain("{{").And.NotContain("{%");
        if (match.Groups["part"].Value == "body")
        {
            output.Should().Contain("Epson WorkForce WF-3640").And.Contain("SUB-000209").And.Contain("Shop");
            // the subscription ID opens that subscription (after sign-in, when the customer is signed out)
            output.Should().Contain(@"<a href=""https://shop.example.com/account/subscriptions?subscription=s1"" style=""color:#1f2933"">SUB-000209</a>");
            if (match.Groups["type"].Value == nameof(SubscriptionCancelledEmailNotification))
            {
                // Subscribe again is a button (the store's accent colour) to the product page.
                output.Should().Contain(@"<a href=""https://shop.example.com/product/p1"" style=""display:inline-block;margin-top:8px;background:#1f2933;color:#ffffff");
            }
        }
    }

    public static TheoryData<string> ReviewRequiredBodies()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(TemplatesPath, "RenewalReviewRequiredEmailNotification_body*.html"))
        {
            data.Add(Path.GetFileName(file));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(ReviewRequiredBodies))]
    public async Task A_changed_configuration_lists_the_options_and_marks_the_missing_one(string fileName)
    {
        var template = Template.ParseLiquid(await ReadWithLayoutAsync(fileName));
        var model = CreateModel(typeof(RenewalReviewRequiredEmailNotification));
        model.Renewal.ReviewReasonCode = RenewalReviewReasonCode.ConfigurationChanged;
        model.Lines[0].ConfigurationLines = new List<SubscriptionEmailConfigurationLine>
        {
            new() { Text = "Drinks: Fanta Mango × 6" },
            new() { Text = "Snacks: Pretzels × 2", IsAvailable = false },
        };
        var context = new LiquidTemplateContext
        {
            StrictVariables = true,
            TemplateLoaderLexerOptions = new LexerOptions { Lang = ScriptLang.Liquid, Mode = ScriptMode.Default },
        };
        var scriptObject = new ScriptObject();
        scriptObject.Import(model);
        context.PushGlobal(scriptObject);

        // the texts are escaped in the email (× becomes &#215;)
        var output = System.Net.WebUtility.HtmlDecode(await template.RenderAsync(context));

        output.Should().Contain("Drinks: Fanta Mango × 6").And.Contain("Snacks: Pretzels × 2");
        // the missing option is marked, the available one isn't
        output.Should().MatchRegex(@"Pretzels × 2 <span style=""color:#b91c1c"">\(");
        output.Should().NotMatchRegex(@"Fanta Mango × 6 <span");
        output.Should().NotContain("{{").And.NotContain("{%");
    }

    private const string RespondBy = "November 20, 2026 9:00 AM";

    public static TheoryData<string> BodiesThatAskTheCustomerToAct()
    {
        var data = new TheoryData<string>();
        foreach (var pattern in new[] { "RenewalReviewRequiredEmailNotification_body*.html", "RenewalPaymentActionRequiredEmailNotification_body*.html" })
        {
            foreach (var file in Directory.GetFiles(TemplatesPath, pattern))
            {
                data.Add(Path.GetFileName(file));
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(BodiesThatAskTheCustomerToAct))]
    public async Task An_email_that_asks_the_customer_to_act_states_the_deadline(string fileName)
    {
        var type = fileName.StartsWith("RenewalReviewRequired", StringComparison.Ordinal)
            ? typeof(RenewalReviewRequiredEmailNotification)
            : typeof(RenewalPaymentActionRequiredEmailNotification);
        var template = Template.ParseLiquid(await ReadWithLayoutAsync(fileName));

        foreach (var reason in new[] { RenewalReviewReasonCode.PriceIncreased, RenewalReviewReasonCode.ConfigurationChanged })
        {
            var model = CreateModel(type);
            model.Renewal.ReviewReasonCode = reason;
            var context = new LiquidTemplateContext
            {
                StrictVariables = true,
                TemplateLoaderLexerOptions = new LexerOptions { Lang = ScriptLang.Liquid, Mode = ScriptMode.Default },
            };
            var scriptObject = new ScriptObject();
            scriptObject.Import(model);
            context.PushGlobal(scriptObject);

            var output = await template.RenderAsync(context);

            output.Should().Contain($"<strong>{RespondBy}</strong>", "{0} ({1}) names the deadline", fileName, reason);
        }
    }

    public static TheoryData<string, bool, int> EveryTemplateWithStoreSettingsAndLineCounts()
    {
        var data = new TheoryData<string, bool, int>();
        foreach (var file in Directory.GetFiles(TemplatesPath).Select(Path.GetFileName))
        {
            foreach (var allowed in new[] { true, false })
            {
                foreach (var lines in new[] { 1, 2 })
                {
                    data.Add(file, allowed, lines);
                }
            }
        }
        return data;
    }

    /// <summary>
    /// Every template renders whatever the store allows (skip, pause, card change) and with one or several products:
    /// the plural and store-setting branches use only fields the model has.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryTemplateWithStoreSettingsAndLineCounts))]
    public async Task Template_renders_for_every_store_setting_and_product_count(string fileName, bool allowed, int lineCount)
    {
        var match = FileName().Match(fileName);
        var model = CreateModel(typeof(SubscriptionEmailNotificationBase).Assembly.GetType(
            $"{typeof(SubscriptionEmailNotificationBase).Namespace}.{match.Groups["type"].Value}"));
        model.CanSkip = allowed;
        model.CanPause = allowed;
        model.CanChangeCard = allowed;
        while (model.Lines.Count < lineCount)
        {
            model.Lines.Add(model.Lines[0]);
        }
        switch (model)
        {
            case SubscriptionCancelledEmailNotification cancelled:
                cancelled.IsCancelledByStore = allowed;
                break;
            case SubscriptionPausedEmailNotification paused:
                paused.IsPausedByStore = allowed;
                break;
            case RenewalPaymentFailedEmailNotification failed:
                failed.WillRetry = allowed;
                failed.NextAttemptText = allowed ? "December 10, 2026" : string.Empty;
                break;
        }

        var context = new LiquidTemplateContext
        {
            StrictVariables = true,
            TemplateLoaderLexerOptions = new LexerOptions { Lang = ScriptLang.Liquid, Mode = ScriptMode.Default },
        };
        var scriptObject = new ScriptObject();
        scriptObject.Import(model);
        context.PushGlobal(scriptObject);

        var output = await Template.ParseLiquid(await ReadWithLayoutAsync(fileName)).RenderAsync(context);

        output.Should().NotContain("{{").And.NotContain("{%");
        if (match.Groups["type"].Value == nameof(RenewalPaymentFailedEmailNotification) && match.Groups["part"].Value == "body")
        {
            // The card-change button only when the store allows it; otherwise the store is named instead.
            (output.Contains("account/subscriptions?subscription=s1\" style=\"display:inline-block", StringComparison.Ordinal)).Should().Be(allowed);
        }
        if (match.Groups["type"].Value == nameof(SubscriptionPausedEmailNotification) && match.Groups["part"].Value == "body")
        {
            // A pause the store set names the store; the customer's own pause does not.
            output.Contains("<p>Shop", StringComparison.Ordinal).Should().Be(allowed && fileName == "SubscriptionPausedEmailNotification_body.html");
        }
        if (match.Groups["type"].Value == nameof(SubscriptionCreatedEmailNotification) && match.Groups["part"].Value == "subject")
        {
            output.Should().Contain("Shop");
        }
    }

    /// <summary>
    /// A body as the platform renders it: the template, then the layout (the renderer appends an include of the
    /// template's layout, which prints the captured <c>content</c> between the header and the footer).
    /// </summary>
    private static async Task<string> ReadWithLayoutAsync(string fileName)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(TemplatesPath, fileName), TestContext.Current.CancellationToken);
        return fileName.Contains("_body", StringComparison.Ordinal) ? text + await File.ReadAllTextAsync(LayoutPath, TestContext.Current.CancellationToken) : text;
    }

    public static TheoryData<string> Bodies()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(TemplatesPath, "*_body*.html"))
        {
            data.Add(Path.GetFileName(file));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Bodies))]
    public async Task A_body_holds_only_its_own_part_and_the_layout_adds_the_header_and_the_footer(string fileName)
    {
        var body = await File.ReadAllTextAsync(Path.Combine(TemplatesPath, fileName), TestContext.Current.CancellationToken);
        body.Should().StartWith("{% capture content %}").And.EndWith("{% endcapture %}");
        body.Should().NotContain("border-top:1px solid #e5e7eb\">", "the footer lives in the layout")
            .And.NotContain("logo_url", "the header lives in the layout");

        var model = CreateModel(typeof(SubscriptionEmailNotificationBase).Assembly.GetType(
            $"{typeof(SubscriptionEmailNotificationBase).Namespace}.{FileName().Match(fileName).Groups["type"].Value}"));
        var context = new LiquidTemplateContext
        {
            StrictVariables = true,
            TemplateLoaderLexerOptions = new LexerOptions { Lang = ScriptLang.Liquid, Mode = ScriptMode.Default },
        };
        var scriptObject = new ScriptObject();
        scriptObject.Import(model);
        context.PushGlobal(scriptObject);

        var output = await Template.ParseLiquid(await ReadWithLayoutAsync(fileName)).RenderAsync(context);

        output.Should().StartWith("<div style=\"font-family:Arial").And.Contain("<strong style=\"font-size:18px\">Shop</strong>");
        output.Should().Contain("You receive this email because you have a subscription at Shop. Manage your subscriptions on the <a href=\"https://shop.example.com/account/subscriptions\" style=\"color:#1f2933\">subscriptions page</a>.</p></div>");
        output.IndexOf("Epson WorkForce WF-3640", StringComparison.Ordinal).Should().BeGreaterThan(output.IndexOf("Shop</strong>", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_language_has_a_footer_and_the_store_name_goes_into_its_first_sentence()
    {
        foreach (var language in new[] { "en", "de", "es", "fi", "fr", "it", "ja", "no", "pl", "pt", "ru", "sv", "zh", "nb-NO", "xx" })
        {
            var footer = SubscriptionEmailTexts.Footer(language, "Shop");
            footer.Intro.Should().Contain("Shop").And.NotContain("{0}");
            footer.LinkText.Should().NotBeNullOrWhiteSpace();
        }

        SubscriptionEmailTexts.Footer("de-DE", "Shop").LinkText.Should().Be("Abonnementseite");
        SubscriptionEmailTexts.Footer("xx", "Shop").LinkText.Should().Be("subscriptions page");
    }

    private static string LayoutPath
    {
        get
        {
            return Path.Combine(Path.GetDirectoryName(TemplatesPath)!, "NotificationLayouts", ModuleConstants.EmailLayoutName + ".html");
        }
    }

    private static SubscriptionEmailNotificationBase CreateModel(Type type)
    {
        var model = (SubscriptionEmailNotificationBase)Activator.CreateInstance(type);
        model.FirstName = "Alla";
        model.CustomerName = "Alla Volkova";
        model.StoreName = "Shop";
        model.StoreUrl = "https://shop.example.com/";
        model.LogoUrl = string.Empty;
        model.AccentColor = "#1f2933";
        model.ManageUrl = "https://shop.example.com/account/subscriptions?subscription=s1";
        model.SubscriptionsUrl = "https://shop.example.com/account/subscriptions";
        model.OrderUrl = "https://shop.example.com/account/orders/o1";
        model.DeliveryDateText = "November 20, 2026";
        model.CutoffDateText = "November 19, 2026";
        var footer = SubscriptionEmailTexts.Footer("en", "Shop");
        model.FooterIntroText = footer.Intro;
        model.FooterLinkBefore = footer.LinkBefore;
        model.FooterLinkText = footer.LinkText;
        model.FooterLinkAfter = footer.LinkAfter;
        model.RespondByText = RespondBy;
        model.NextDeliveryDateText = "December 20, 2026";
        model.TotalText = "$90.00";
        model.CardText = "Visa •••• 4242";
        model.Lines = new List<SubscriptionEmailLine>
        {
            new()
            {
                SubscriptionId = "s1",
                SubscriptionNumber = "SUB-000209",
                ProductName = "Epson WorkForce WF-3640",
                Quantity = 1,
                FrequencyText = "Every month",
                DiscountText = "Save 10%",
                TotalText = "$90.00",
                NextDateText = "December 20, 2026",
                ManageUrl = "https://shop.example.com/account/subscriptions?subscription=s1",
                ProductId = "p1",
                ProductUrl = "https://shop.example.com/product/p1",
                IsAvailable = false,
                Message = "Only 2 left",
            },
        };
        model.Renewal = new Renewal
        {
            Id = "r1",
            OrderNumber = "CO261120-00007",
            ReviewReasonCode = RenewalReviewReasonCode.PriceIncreased,
            ReviewReason = "The total went up.",
        };
        model.Subscriptions = new List<Subscription>();

        switch (model)
        {
            case RenewalPaymentActionRequiredEmailNotification actionRequired:
                actionRequired.PaymentUrl = "https://shop.example.com/account/orders/o1/payment";
                break;
            case SubscriptionPausedEmailNotification paused:
                paused.PausedUntilText = string.Empty;
                break;
        }

        return model;
    }

    private static string TemplatesPath
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                directory = directory.Parent;
            }

            directory.Should().NotBeNull("the tests run inside the repository");
            return Path.Combine(directory!.FullName, "src", "VirtoCommerce.ProductSubscription.Web", "NotificationTemplates");
        }
    }
}
