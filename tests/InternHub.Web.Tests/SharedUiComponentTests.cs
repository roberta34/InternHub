using Bunit;
using FluentAssertions;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components;

namespace InternHub.Web.Tests;

public class SharedUiComponentTests
{
    [Theory]
    [InlineData(ButtonVariant.Primary, "app-button--primary")]
    [InlineData(ButtonVariant.Secondary, "app-button--secondary")]
    [InlineData(ButtonVariant.Ghost, "app-button--ghost")]
    [InlineData(ButtonVariant.Danger, "app-button--danger")]
    public void Given_AppButtonVariant_WhenRendered_ThenUsesRequiredIntent(
        ButtonVariant variant,
        string expectedClass)
    {
        using var context = new BunitContext();

        var component = context.Render<AppButton>(parameters => parameters
            .Add(parameter => parameter.Variant, variant)
            .AddChildContent("Continue"));

        component.Find("button").ClassList.Should().Contain(expectedClass);
    }

    [Fact]
    public void Given_AppButton_WhenRendered_ThenUsesSafeDefaultsAndPreservesAttributes()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<AppButton>(parameters => parameters
            .AddChildContent("Save")
            .AddUnmatched("data-testid", "save-action")
            .AddUnmatched("class", "feature-action"));

        // Assert
        var button = component.Find("button");
        button.GetAttribute("type").Should().Be("button");
        button.GetAttribute("data-testid").Should().Be("save-action");
        button.ClassList.Should().Contain(["app-button", "app-button--primary", "feature-action"]);
        button.TextContent.Trim().Should().Be("Save");
    }

    [Fact]
    public void Given_LoadingAppButton_WhenClicked_ThenStaysDisabledAndDoesNotInvokeCallback()
    {
        // Arrange
        using var context = new BunitContext();
        var clickCount = 0;
        var component = context.Render<AppButton>(parameters => parameters
            .Add(parameter => parameter.IsLoading, true)
            .Add(parameter => parameter.LoadingText, "Saving...")
            .Add(parameter => parameter.OnClick, () => clickCount++));

        // Act
        component.Find("button").Click();

        // Assert
        var button = component.Find("button");
        button.HasAttribute("disabled").Should().BeTrue();
        button.GetAttribute("aria-busy").Should().Be("true");
        button.TextContent.Trim().Should().Be("Saving...");
        clickCount.Should().Be(0);
    }

    [Fact]
    public void Given_EnabledAppButton_WhenClicked_ThenInvokesEventCallback()
    {
        using var context = new BunitContext();
        var clickCount = 0;
        var component = context.Render<AppButton>(parameters => parameters
            .Add(parameter => parameter.OnClick, () => clickCount++)
            .AddChildContent("Save"));

        component.Find("button").Click();

        clickCount.Should().Be(1);
    }

    [Fact]
    public void Given_DisabledAppButton_WhenClicked_ThenDoesNotInvokeCallback()
    {
        using var context = new BunitContext();
        var clickCount = 0;
        var component = context.Render<AppButton>(parameters => parameters
            .Add(parameter => parameter.Disabled, true)
            .Add(parameter => parameter.OnClick, () => clickCount++)
            .AddChildContent("Save"));

        component.Find("button").Click();

        component.Find("button").HasAttribute("disabled").Should().BeTrue();
        clickCount.Should().Be(0);
    }

    [Fact]
    public void Given_AppCard_WhenRendered_ThenComposesHeaderBodyAndFooter()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<AppCard>(parameters => parameters
            .Add(parameter => parameter.Title, "Application")
            .Add(parameter => parameter.Subtitle, "Submitted today")
            .AddChildContent("Application details")
            .Add(parameter => parameter.FooterContent, "Card actions"));

        // Assert
        component.Find(".app-card__title").TextContent.Should().Be("Application");
        component.Find(".app-card__subtitle").TextContent.Should().Be("Submitted today");
        component.Find(".app-card__body").TextContent.Trim().Should().Be("Application details");
        component.Find(".app-card__footer").TextContent.Trim().Should().Be("Card actions");
    }

    [Fact]
    public void Given_ErrorAlert_WhenRendered_ThenAnnouncesAssertivelyAndCanBeDismissed()
    {
        // Arrange
        using var context = new BunitContext();
        var dismissed = false;
        var component = context.Render<AppAlert>(parameters => parameters
            .Add(parameter => parameter.Variant, AlertVariant.Error)
            .Add(parameter => parameter.Title, "Could not save")
            .Add(parameter => parameter.Dismissible, true)
            .Add(parameter => parameter.OnDismiss, () => dismissed = true)
            .AddChildContent("Try again."));

        // Act
        component.Find("button").Click();

        // Assert
        var alert = component.Find("section");
        alert.GetAttribute("role").Should().Be("alert");
        alert.GetAttribute("aria-live").Should().Be("assertive");
        alert.TextContent.Should().Contain("Could not save").And.Contain("Try again.");
        dismissed.Should().BeTrue();
    }

    [Theory]
    [InlineData(AlertVariant.Info, "status", "polite")]
    [InlineData(AlertVariant.Success, "status", "polite")]
    [InlineData(AlertVariant.Warning, "status", "polite")]
    [InlineData(AlertVariant.Error, "alert", "assertive")]
    public void Given_AlertSeverity_WhenRendered_ThenUsesSemanticAnnouncement(
        AlertVariant variant,
        string role,
        string liveMode)
    {
        using var context = new BunitContext();

        var component = context.Render<AppAlert>(parameters => parameters
            .Add(parameter => parameter.Variant, variant)
            .AddChildContent("Message"));

        component.Find("section").GetAttribute("role").Should().Be(role);
        component.Find("section").GetAttribute("aria-live").Should().Be(liveMode);
        component.Find("section").ClassList.Should()
            .Contain($"app-alert--{variant.ToString().ToLowerInvariant()}");
    }

    [Fact]
    public void Given_StatusBadge_WhenRendered_ThenAppliesSemanticVariant()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<StatusBadge>(parameters => parameters
            .Add(parameter => parameter.Text, "Accepted")
            .Add(parameter => parameter.Variant, StatusBadgeVariant.Success));

        // Assert
        var badge = component.Find("span");
        badge.TextContent.Trim().Should().Be("Accepted");
        badge.ClassList.Should().Contain("status-badge--success");
    }

    [Fact]
    public void Given_StatusBadgeWithoutText_WhenRendered_ThenProvidesReadableDefault()
    {
        using var context = new BunitContext();

        var component = context.Render<StatusBadge>();

        component.Find("span").TextContent.Should().Be("Status");
    }

    [Fact]
    public void Given_LoadingIndicator_WhenRendered_ThenExposesStatusText()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<LoadingIndicator>(parameters => parameters
            .Add(parameter => parameter.Label, "Loading offers..."));

        // Assert
        var status = component.Find("[role='status']");
        status.GetAttribute("aria-live").Should().Be("polite");
        status.TextContent.Trim().Should().Be("Loading offers...");
    }

    [Fact]
    public void Given_EmptyState_WhenRendered_ThenLabelsTheRegionAndShowsActions()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<EmptyState>(parameters => parameters
            .Add(parameter => parameter.Id, "applications-empty")
            .Add(parameter => parameter.Title, "No applications yet")
            .Add(parameter => parameter.Description, "Browse an internship to get started.")
            .Add(parameter => parameter.Actions, "Browse internships"));

        // Assert
        var region = component.Find("section");
        region.GetAttribute("aria-labelledby").Should().Be("applications-empty-title");
        component.Find("#applications-empty-title").TextContent.Should().Be("No applications yet");
        component.Find(".empty-state__actions").TextContent.Should().Be("Browse internships");
    }

    [Fact]
    public void Given_PageHeader_WhenRendered_ThenUsesOnePageHeadingAndOptionalActions()
    {
        // Arrange
        using var context = new BunitContext();

        // Act
        var component = context.Render<PageHeader>(parameters => parameters
            .Add(parameter => parameter.Eyebrow, "Student workspace")
            .Add(parameter => parameter.Title, "My applications")
            .Add(parameter => parameter.Description, "Track every internship application.")
            .Add(parameter => parameter.Actions, "New application"));

        // Assert
        component.FindAll("h1").Should().ContainSingle();
        component.Find("h1").TextContent.Should().Be("My applications");
        component.Find(".page-header__actions").TextContent.Should().Be("New application");
    }
}
