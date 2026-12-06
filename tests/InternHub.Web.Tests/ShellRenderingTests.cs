using Bunit;
using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Layout;
using InternHub.Web.Shell.Navigation;
using InternHub.Web.Shell.Extensions;
using InternHub.Web.Shell.Support;
using InternHub.Web.Shared.Components;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Tests;

public class ShellRenderingTests
{
    [Fact]
    public void Given_AnonymousUser_When_AppShellRenders_Then_ShowsAcademicShellAndContent()
    {
        // Arrange
        using var context = CreateContext(new AnonymousCurrentUserContext());

        // Act
        var component = context.Render<AppShell>(parameters =>
            parameters.AddChildContent("<h1>Academic content</h1>"));

        // Assert
        component.Find("header.site-header").Should().NotBeNull();
        component.Find(".brand__name").TextContent.Should().Be("internhub.");
        component.Find(".brand__tagline").TextContent.Should().Be("YOUR NEXT CHAPTER");
        component.Find("main#main-content h1").TextContent.Should().Be("Academic content");
        component.Find("footer.site-footer").TextContent.Should()
            .Contain("University internships, made better.");
    }

    [Fact]
    public void Given_AnonymousUser_When_AppShellRenders_Then_ShowsNoRoleNavigationItems()
    {
        // Arrange
        using var context = CreateContext(new AnonymousCurrentUserContext());

        // Act
        var component = context.Render<AppShell>();

        // Assert
        component.Find(".user-menu__anonymous").TextContent.Should().Be("Not signed in");
        component.Find(".user-menu__sign-in").GetAttribute("href").Should().Be(AppRoutes.SignIn);
        component.Find("nav[aria-label='Primary navigation']")
            .QuerySelectorAll("a")
            .Should()
            .BeEmpty();
        component.FindAll("button[aria-label='Toggle primary navigation']").Should().BeEmpty();
    }

    [Fact]
    public void Given_StudentContext_When_RoleNavigationRenders_Then_UsesStudentDefinitions()
    {
        // Arrange
        var student = new CurrentUserState(true, "Student name", UserRole.Student);
        using var context = CreateContext(new FixedCurrentUserContext(student));

        // Act
        var component = context.Render<RoleNavigation>();

        // Assert
        var links = component.FindAll("a");
        links.Select(link => link.TextContent.Trim()).Should()
            .Equal(NavigationDefinitions.ForRole(UserRole.Student).Select(item => item.Label));
        links.Select(link => link.GetAttribute("href")).Should()
            .Equal(NavigationDefinitions.ForRole(UserRole.Student).Select(item => item.Route));
    }

    private static BunitContext CreateContext(ICurrentUserContext currentUserContext)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(currentUserContext);
        context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService());
        context.Services.AddSingleton<ISupportNavigationState, InactiveSupportNavigationState>();
        context.Services.AddSingleton<IShellExtensionSlots, EmptyShellExtensionSlots>();
        context.Services.AddScoped<ToastService>();
        return context;
    }

    private sealed class FixedCurrentUserContext(CurrentUserState currentUser) : ICurrentUserContext
    {
        public CurrentUserState CurrentUser { get; } = currentUser;

        public event EventHandler? CurrentUserChanged
        {
            add { }
            remove { }
        }
    }
}
