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

public class RoutingTests
{
    [Fact]
    public void Given_App_When_Rendered_Then_UsesCascadingAuthorizationRouting()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);

        var component = context.Render<App>();

        component.FindComponent<CascadingAuthenticationState>().Should().NotBeNull();
        component.FindComponent<AuthorizeRouteView>().Should().NotBeNull();
    }

    [Fact]
    public void Given_PublicHomeRoute_When_Navigated_Then_RendersLandingAndAuthenticationLinks()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);
        var component = context.Render<App>();

        Navigate(context, AppRoutes.Home);

        component.WaitForAssertion(() =>
        {
            component.Find("h1").TextContent.Should().Be("Find your place to begin.");
            component.Find("nav[aria-label='Get started'] a[href='/sign-in']").Should().NotBeNull();
            component.Find("nav[aria-label='Get started'] a[href='/register']").Should().NotBeNull();
        });
    }

    [Fact]
    public void Given_DevelopmentKnownRoute_When_Navigated_Then_ShowsSinglePlaceholderFallback()
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        SetCurrentUser(context, UserRole.Student);
        var component = context.Render<App>();

        Navigate(context, AppRoutes.StudentApplications);

        component.WaitForAssertion(() =>
        {
            component.Find("h1").TextContent.Should().Be("Applications");
            component.Find("[role='status']").TextContent.Should().Contain("still in development");
            component.Markup.Should().NotContain("404 — Not found");
        });
    }

    [Fact]
    public void Given_UnknownRoute_When_Navigated_Then_Shows404()
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        var component = context.Render<App>();

        Navigate(context, "/route-that-is-not-registered");

        component.WaitForAssertion(() =>
            component.Find("h1").TextContent.Should().Be("404 — Not found"));
    }

    [Theory]
    [InlineData("/counter")]
    [InlineData("/weather")]
    public void Given_RemovedTemplateRoute_When_Navigated_Then_Shows404(string route)
    {
        using var context = CreateContext(includeDevelopmentRoutes: true);
        var component = context.Render<App>();

        Navigate(context, route);

        component.WaitForAssertion(() =>
            component.Find("h1").TextContent.Should().Be("404 — Not found"));
    }

    [Fact]
    public void Given_ProductionKnownRoute_When_Navigated_Then_Shows404InsteadOfPlaceholder()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);
        SetCurrentUser(context, UserRole.Student);
        var component = context.Render<App>();

        Navigate(context, AppRoutes.StudentApplications);

        component.WaitForAssertion(() =>
            component.Find("h1").TextContent.Should().Be("404 — Not found"));
    }

    [Fact]
    public void Given_AuthenticatedUser_When_ForbiddenRenders_Then_Shows403State()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton<ICurrentUserContext>(new MutableCurrentUserContext(
            new CurrentUserState(true, "Admin name", UserRole.Admin)));

        var component = context.Render<Forbidden>();

        component.Find("h1").TextContent.Should().Be("403 — Access denied");
    }

    [Fact]
    public void Given_AnonymousUser_When_ForbiddenRenders_Then_ShowsAuthenticationStateWithoutRedirect()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton<ICurrentUserContext>(new AnonymousCurrentUserContext());

        var component = context.Render<Forbidden>();

        component.Find("h1").TextContent.Should().Be("Authentication required");
        component.Find("a").GetAttribute("href").Should().Be(AppRoutes.SignIn);
    }

    [Fact]
    public void Given_AnonymousUser_When_ProtectedRouteIsRequested_Then_RedirectsToSignInWithReturnUrl()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);
        var component = context.Render<Pages.NotFound>();

        Navigate(context, AppRoutes.StudentApplications);

        component.WaitForAssertion(() =>
        {
            var uri = context.Services.GetRequiredService<NavigationManager>().Uri;
            uri.Should().StartWith($"http://localhost{AppRoutes.SignIn}?returnUrl=");
            Uri.UnescapeDataString(uri).Should().Contain(
                $"returnUrl={AppRoutes.StudentApplications}");
        });
    }

    [Fact]
    public void GivenWrongRole_WhenProtectedRouteIsRequested_ThenShows403AndPreservesAuthentication()
    {
        using var context = CreateContext(includeDevelopmentRoutes: false);
        var currentUser = new MutableCurrentUserContext(new CurrentUserState(
            true,
            "Demo student",
            UserRole.Student));
        context.Services.AddSingleton<ICurrentUserContext>(currentUser);
        var component = context.Render<Pages.NotFound>();

        Navigate(context, AppRoutes.RecruiterInternshipPostings);

        component.WaitForAssertion(() =>
            component.Find("h1").TextContent.Should().Be("403 — Access denied"));
        currentUser.CurrentUser.IsAuthenticated.Should().BeTrue();
    }

    private static BunitContext CreateContext(bool includeDevelopmentRoutes)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.RemoveAll<AuthenticationStateProvider>();
        context.Services.AddFrontendFeatures(
            FrontendFeatureRegistry.Create(includeDevelopmentRoutes));
        context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService());
        return context;
    }

    private static void SetCurrentUser(BunitContext context, UserRole role)
    {
        var currentUser = new MutableCurrentUserContext();
        currentUser.SetCurrentUser(new CurrentUserState(true, "Demo user", role));
        context.Services.AddSingleton<ICurrentUserContext>(currentUser);
    }

    private static void Navigate(BunitContext context, string route)
    {
        var navigationManager = context.Services.GetRequiredService<NavigationManager>();
        navigationManager.NavigateTo(route);
    }
}
