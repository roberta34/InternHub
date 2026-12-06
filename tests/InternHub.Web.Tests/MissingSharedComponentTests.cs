using Bunit;
using FluentAssertions;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components;

namespace InternHub.Web.Tests;

public class MissingSharedComponentTests
{
    [Fact]
    public void GivenEnabledTextLink_WhenRendered_ThenShowsAccessibleDestinationAndClass()
    {
        using var context = new BunitContext();

        var component = context.Render<TextLink>(parameters => parameters
            .Add(parameter => parameter.Href, "/offers")
            .Add(parameter => parameter.AccessibleLabel, "Browse current offers")
            .AddChildContent("See offers")
            .AddUnmatched("class", "feature-link"));

        var link = component.Find("a");
        link.GetAttribute("href").Should().Be("/offers");
        link.GetAttribute("aria-label").Should().Be("Browse current offers");
        link.ClassList.Should().Contain(["text-link", "feature-link"]);
        link.TextContent.Should().Be("See offers");
    }

    [Fact]
    public void GivenDisabledTextLink_WhenRendered_ThenCannotNavigateOrEnterTabOrder()
    {
        using var context = new BunitContext();

        var component = context.Render<TextLink>(parameters => parameters
            .Add(parameter => parameter.Href, "/offers")
            .Add(parameter => parameter.Disabled, true)
            .AddChildContent("Browse offers"));

        var disabledLink = component.Find("[aria-disabled='true']");
        disabledLink.TagName.Should().Be("SPAN");
        disabledLink.HasAttribute("href").Should().BeFalse();
        disabledLink.HasAttribute("tabindex").Should().BeFalse();
        disabledLink.TextContent.Should().Be("Browse offers");
    }

    [Fact]
    public void GivenFormFieldWithHelpAndError_WhenRendered_ThenAssociatesLabelAndInputAccessibly()
    {
        using var context = new BunitContext();
        var component = context.Render<FormField>(parameters => parameters
            .Add(parameter => parameter.Id, "email")
            .Add(parameter => parameter.Label, "Email address")
            .Add(parameter => parameter.Required, true)
            .Add(parameter => parameter.HelpText, "Use your university email.")
            .Add(parameter => parameter.Error, "Enter a valid email address.")
            .Add(parameter => parameter.Input, RenderInput));

        var input = component.Find("input");
        input.GetAttribute("id").Should().Be("email");
        input.GetAttribute("aria-required").Should().Be("true");
        input.GetAttribute("aria-invalid").Should().Be("true");
        input.GetAttribute("aria-describedby").Should().Be("email-help email-error");
        component.Find("label").GetAttribute("for").Should().Be("email");
        component.Find("#email-help").TextContent.Should().Contain("university email");
        component.Find("#email-error").GetAttribute("role").Should().Be("alert");
        component.Find(".form-field__required").GetAttribute("aria-hidden").Should().Be("true");
    }

    [Fact]
    public void GivenFormFieldWithoutError_WhenRendered_ThenProvidesGeneratedIdAndOptionalHelpAssociation()
    {
        using var context = new BunitContext();
        var component = context.Render<FormField>(parameters => parameters
            .Add(parameter => parameter.Label, "Full name")
            .Add(parameter => parameter.HelpText, "Enter your name.")
            .Add(parameter => parameter.Input, RenderInput));

        var input = component.Find("input");
        var inputId = input.GetAttribute("id");
        inputId.Should().StartWith("form-field-");
        component.Find("label").GetAttribute("for").Should().Be(inputId);
        input.GetAttribute("aria-invalid").Should().Be("false");
        input.GetAttribute("aria-describedby").Should().Be($"{inputId}-help");
        component.FindAll("[role='alert']").Should().BeEmpty();
    }

    [Fact]
    public void GivenSkillChip_WhenRendered_ThenUsesNeutralReadableAppearance()
    {
        using var context = new BunitContext();

        var component = context.Render<SkillChip>(parameters => parameters
            .Add(parameter => parameter.Label, "C#")
            .AddUnmatched("data-testid", "skill"));

        component.Find("[data-testid='skill']").TextContent.Should().Be("C#");
        component.Find(".skill-chip").ClassList.Should().NotContain("skill-chip--success");
    }

    [Theory]
    [InlineData("Acme Corporation", "AC")]
    [InlineData("openAI", "OP")]
    [InlineData("  North Star Labs ", "NL")]
    [InlineData("", "—")]
    public void GivenCompanyName_WhenRendered_ThenDerivesInitialsWithoutInventedLogo(
        string companyName,
        string expectedInitials)
    {
        using var context = new BunitContext();

        var component = context.Render<CompanyMark>(parameters => parameters
            .Add(parameter => parameter.CompanyName, companyName));

        component.Find("[role='img']").TextContent.Should().Be(expectedInitials);
        component.Find("[role='img']").GetAttribute("aria-label").Should().Be(
            string.IsNullOrWhiteSpace(companyName) ? "Company" : companyName.Trim());
        component.FindAll("img").Should().BeEmpty();
    }

    [Fact]
    public void GivenLoadingSkeleton_WhenRendered_ThenProvidesBusyRegionAndMultiplePlaceholders()
    {
        using var context = new BunitContext();

        var component = context.Render<LoadingSkeleton>(parameters => parameters
            .Add(parameter => parameter.Lines, 4)
            .Add(parameter => parameter.ShowHeading, true)
            .Add(parameter => parameter.Label, "Loading applicant details..."));

        var region = component.Find("[aria-busy='true']");
        region.GetAttribute("role").Should().Be("status");
        region.GetAttribute("aria-label").Should().Be("Loading applicant details...");
        component.FindAll(".loading-skeleton__line").Should().HaveCount(5);
        component.Find(".loading-skeleton__line--heading").Should().NotBeNull();
        component.FindAll(".loading-skeleton__line[aria-hidden='true']").Should().HaveCount(5);
    }

    [Fact]
    public void GivenLoadingSkeletonWithExcessiveLineCount_WhenRendered_ThenCapsPlaceholderCount()
    {
        using var context = new BunitContext();

        var component = context.Render<LoadingSkeleton>(parameters =>
            parameters.Add(parameter => parameter.Lines, 100));

        component.FindAll(".loading-skeleton__line").Should().HaveCount(12);
    }

    private static RenderFragment<FormFieldInputContext> RenderInput =>
        templateContext => builder =>
        {
            builder.OpenElement(0, "input");
            builder.AddAttribute(1, "id", templateContext.InputId);
            builder.AddAttribute(2, "aria-required", templateContext.IsRequired ? "true" : "false");
            builder.AddAttribute(3, "aria-invalid", templateContext.IsInvalid ? "true" : "false");
            builder.AddAttribute(4, "aria-describedby", templateContext.DescribedBy);
            builder.CloseElement();
        };
}
