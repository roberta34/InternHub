using Bunit;
using FluentAssertions;
using InternHub.Web.Features;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Web.Tests;

public sealed class DesignCatalogTests
{
    [Fact]
    public void GivenDevelopmentRegistry_WhenNavigatingToDesignRoute_ThenRendersSharedCatalog()
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        var component = context.Render<App>();

        Navigate(context, "/_design");

        component.WaitForAssertion(() =>
        {
            component.Find("h1").TextContent.Should().Be("Shared component catalog");
            component.Find(".design-catalog").Should().NotBeNull();
            component.Find("[aria-label='Synthetic catalog rows'] table").Should().NotBeNull();
            component.Find(".form-field__error").TextContent.Should()
                .Contain("Example validation message");
            component.Find("[role='tablist']").Should().NotBeNull();
            component.Find("[aria-label='Pagination']").Should().NotBeNull();
            component.FindAll(".design-catalog__inspect")
                .Should().NotBeEmpty()
                .And.OnlyContain(button =>
                    button.HasAttribute("disabled") && !button.HasAttribute("onclick"));
            component.FindAll("button").Select(button => button.TextContent.Trim())
                .Should().Contain(["Open confirmation dialog", "Show success toast"]);
        });
    }

    [Fact]
    public void GivenProductionRegistry_WhenNavigatingToDesignRoute_ThenShowsNotFoundWithoutCatalog()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);
        var component = context.Render<App>();

        Navigate(context, "/_design");

        component.WaitForAssertion(() =>
        {
            component.Find("h1").TextContent.Should().Be("404 — Not found");
            component.FindAll(".design-catalog").Should().BeEmpty();
        });
    }

    [Fact]
    public void GivenDevelopmentCatalog_WhenPagerAndStateControlsAreUsed_ThenUpdatesLocalExamples()
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        var component = context.Render<App>();
        Navigate(context, "/_design");
        component.WaitForAssertion(() => component.Find(".design-catalog").Should().NotBeNull());

        var pager = component.Find("[aria-label='Pagination']");
        pager.QuerySelector("[aria-label='Next page']")!.Click();
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("2 of 3");
        component.FindAll(".design-catalog__selection")
            .Should().Contain(item => item.TextContent.Contains("Synthetic page: 2"));

        pager.QuerySelector("[aria-label='Previous page']")!.Click();
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("1 of 3");

        pager.QuerySelector("select")!.Change("10");
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("1 of 2");
        pager.QuerySelector(".pager__summary")!.TextContent.Should().Be("Showing 1–10 of 12");

        pager.QuerySelector("select")!.Change("5");
        pager.QuerySelector("[aria-label='Next page']")!.Click();
        pager.QuerySelector("[aria-label='Next page']")!.Click();
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("3 of 3");
        component.FindAll(".design-catalog__selection")
            .Should().Contain(item => item.TextContent.Contains(
                "Synthetic page: 3 · Page size: 5 · 12 available items"));

        component.FindAll("button").Single(button => button.TextContent.Contains("Toggle zero results")).Click();
        pager.QuerySelector(".pager__summary")!.TextContent.Should().Be("Showing 0–0 of 0");
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("0 of 0");
        pager.QuerySelector("[aria-label='Next page']")!.HasAttribute("disabled").Should().BeTrue();
        component.FindAll(".design-catalog__selection")
            .Should().Contain(item => item.TextContent.Contains(
                "Synthetic page: 1 · Page size: 5 · 0 available items"));
        component.Find(".data-table__state").TextContent.Should().Contain("No local examples.");

        component.FindAll("button").Single(button => button.TextContent.Contains("Toggle zero results")).Click();
        pager.QuerySelector(".pager__summary")!.TextContent.Should().Be("Showing 1–5 of 12");
        pager.QuerySelector(".pager__page")!.TextContent.Should().Be("1 of 3");
        component.FindAll(".design-catalog__selection")
            .Should().Contain(item => item.TextContent.Contains(
                "Synthetic page: 1 · Page size: 5 · 12 available items"));
        component.FindAll("[aria-label='Synthetic catalog rows'] tbody tr").Should().HaveCount(5);

        component.FindAll("button").Single(button => button.TextContent.Contains("Toggle loading")).Click();
        component.Find(".data-table__state[aria-busy='true']").Should().NotBeNull();
        component.FindAll("table[aria-label='Synthetic catalog rows']").Should().BeEmpty();

        component.FindAll("button").Single(button => button.TextContent.Contains("Toggle loading")).Click();
        component.FindAll("button").Single(button => button.TextContent.Contains("Toggle empty state")).Click();
        component.Find(".data-table__state").TextContent.Should().Contain("No local examples.");
    }

    [Fact]
    public void GivenDevelopmentCatalog_WhenInteractiveExamplesAreUsed_ThenTabsDialogAndToastRespond()
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        var component = context.Render<App>();
        Navigate(context, "/_design");
        component.WaitForAssertion(() => component.Find(".design-catalog").Should().NotBeNull());

        component.FindAll("[role='tab']").Single(tab => tab.TextContent.Contains("Available")).Click();
        component.FindAll(".design-catalog__selection")
            .Should().Contain(item => item.TextContent.Contains("Selected tab: available"));

        component.FindAll("button").Single(button => button.TextContent.Contains("Open confirmation dialog")).Click();
        component.Find("[role='dialog']").Should().NotBeNull();
        component.Find("[role='dialog'] button.confirm-dialog__button--confirm").Click();
        component.FindAll("[role='status']")
            .Should().Contain(item => item.TextContent.Contains("Presentation action confirmed."));
        component.FindAll("[role='dialog']").Should().BeEmpty();

        component.FindAll("button").Single(button => button.TextContent.Contains("Show success toast")).Click();
        var successToast = component.FindAll(".toast")
            .Single(toast => toast.TextContent.Contains("Success presentation notification."));
        successToast.GetAttribute("aria-live").Should().Be("polite");
    }

    private static BunitContext CreateContext(bool includeDevelopmentRoutes)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.RemoveAll<AuthenticationStateProvider>();
        context.Services.AddFrontendFeatures(
            FrontendFeatureRegistry.Create(includeDevelopmentRoutes));
        var currentUser = new MutableCurrentUserContext();
        currentUser.SetCurrentUser(new CurrentUserState(true, "Catalog test context", UserRole.Recruiter));
        context.Services.AddSingleton<ICurrentUserContext>(currentUser);
        context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService());
        return context;
    }

    private static void Navigate(BunitContext context, string route) =>
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(route);
}
