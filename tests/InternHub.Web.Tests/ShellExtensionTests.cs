using Bunit;
using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Extensions;
using InternHub.Web.Shell.Layout;
using InternHub.Web.Shell.Navigation;
using InternHub.Web.Shell.Support;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Tests;

public class ShellExtensionTests
{
    [Fact]
    public void Given_EmptySlots_When_ShellRenders_Then_NoExtensionMarkupIsAdded()
    {
        using var context = CreateContext(
            new CurrentUserState(true, "Recruiter name", UserRole.Recruiter));

        var component = context.Render<AppShell>();

        component.FindAll("[data-shell-slot]").Should().BeEmpty();
    }

    [Fact]
    public void Given_RecruiterContribution_When_HeaderRenders_Then_NotificationSlotIsVisible()
    {
        var slots = new TestShellExtensionSlots(
            recruiterNotifications: TextFragment("Notification contribution"));
        using var context = CreateContext(
            new CurrentUserState(true, "Recruiter name", UserRole.Recruiter),
            slots: slots);

        var component = context.Render<Header>();

        component.Find("[data-shell-slot='recruiter-notifications']")
            .TextContent.Should().Be("Notification contribution");
    }

    [Fact]
    public void Given_NonRecruiter_When_HeaderRenders_Then_NotificationContributionIsHidden()
    {
        var slots = new TestShellExtensionSlots(
            recruiterNotifications: TextFragment("Notification contribution"));
        using var context = CreateContext(
            new CurrentUserState(true, "Student name", UserRole.Student),
            slots: slots);

        var component = context.Render<Header>();

        component.FindAll("[data-shell-slot='recruiter-notifications']").Should().BeEmpty();
    }

    [Fact]
    public void Given_ActiveSupportAdmin_When_ShellRenders_Then_BannerAndReadOnlyNavigationAreVisible()
    {
        var supportState = new TestSupportNavigationState(SupportNavigationStatus.Active);
        var slots = new TestShellExtensionSlots(
            supportSessionBanner: TextFragment("Support session contribution"));
        using var context = CreateContext(
            new CurrentUserState(true, "Admin name", UserRole.Admin),
            supportState,
            slots);

        var component = context.Render<AppShell>();

        component.Find("[data-shell-slot='support-session-banner']")
            .TextContent.Should().Be("Support session contribution");
        component.Find(".user-menu__role").TextContent.Should().Be("Admin");
        component.FindAll("nav[aria-label='Primary navigation'] a")
            .Select(link => link.GetAttribute("href"))
            .Should().Equal(
                AppRoutes.AdminSupportProfile,
                AppRoutes.AdminSupportApplications);
    }

    [Fact]
    public void GivenSupportBannerComponent_WhenProvidedThroughExistingShellSlot_ThenRendersAndRetainsCallback()
    {
        var ended = 0;
        var banner = (RenderFragment)(builder =>
        {
            builder.OpenComponent<SupportSessionBanner>(0);
            builder.AddAttribute(1, nameof(SupportSessionBanner.Status), SupportSessionStatus.Active);
            builder.AddAttribute(2, nameof(SupportSessionBanner.StudentName), "Real student");
            builder.AddAttribute(3, nameof(SupportSessionBanner.OnEnd), EventCallback.Factory.Create(
                this,
                () => ended++));
            builder.CloseComponent();
        });
        var state = new TestSupportNavigationState(SupportNavigationStatus.Active);
        var slots = new TestShellExtensionSlots(supportSessionBanner: banner);
        using var context = CreateContext(
            new CurrentUserState(true, "Admin", UserRole.Admin),
            state,
            slots);

        var component = context.Render<AppShell>();

        component.Find("[data-shell-slot='support-session-banner'] .support-session-banner__student")
            .TextContent.Should().Be("Real student");
        component.Find("[data-shell-slot='support-session-banner'] button").Click();
        ended.Should().Be(1);
    }

    [Fact]
    public void Given_SupportStateChange_When_ShellIsMounted_Then_ShellUpdatesWithoutIdentityChange()
    {
        var supportState = new TestSupportNavigationState();
        var slots = new TestShellExtensionSlots(
            supportSessionBanner: TextFragment("Support session contribution"));
        using var context = CreateContext(
            new CurrentUserState(true, "Admin name", UserRole.Admin),
            supportState,
            slots);
        var component = context.Render<AppShell>();

        supportState.SetStatus(SupportNavigationStatus.Reconnecting);

        component.WaitForAssertion(() =>
        {
            component.Find("[data-shell-slot='support-session-banner']").Should().NotBeNull();
            component.Find(".user-menu__role").TextContent.Should().Be("Admin");
            component.FindAll("nav[aria-label='Primary navigation'] a").Should().HaveCount(2);
        });
    }

    [Fact]
    public void Given_CurrentUserChange_When_ShellIsMounted_Then_RoleShellUpdates()
    {
        var currentUser = new MutableCurrentUserContext();
        var slots = new TestShellExtensionSlots(
            recruiterNotifications: TextFragment("Notification contribution"));
        using var context = CreateContext(
            CurrentUserState.Anonymous,
            currentUserContext: currentUser,
            slots: slots);
        var component = context.Render<AppShell>();

        currentUser.SetCurrentUser(
            new CurrentUserState(true, "Recruiter name", UserRole.Recruiter));

        component.WaitForAssertion(() =>
        {
            component.Find(".user-menu__role").TextContent.Should().Be("Recruiter");
            component.Find("[data-shell-slot='recruiter-notifications']").Should().NotBeNull();
            component.FindAll("nav[aria-label='Primary navigation'] a").Should().HaveCount(4);
        });
    }

    private static BunitContext CreateContext(
        CurrentUserState user,
        ISupportNavigationState? supportState = null,
        IShellExtensionSlots? slots = null,
        ICurrentUserContext? currentUserContext = null)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(
            currentUserContext ?? new MutableCurrentUserContext(user));
        context.Services.AddSingleton<IAuthSessionService>(new StubAuthSessionService());
        context.Services.AddSingleton(
            supportState ?? new TestSupportNavigationState());
        context.Services.AddSingleton(slots ?? new EmptyShellExtensionSlots());
        context.Services.AddScoped<ToastService>();
        return context;
    }

    private static RenderFragment TextFragment(string text) => builder =>
        builder.AddContent(0, text);
}
