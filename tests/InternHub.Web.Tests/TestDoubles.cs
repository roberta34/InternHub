using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Extensions;
using InternHub.Web.Shell.Support;
using Microsoft.AspNetCore.Components;

namespace InternHub.Web.Tests;

internal sealed class MutableCurrentUserContext(
    CurrentUserState? initialUser = null) : ICurrentUserContext
{
    public CurrentUserState CurrentUser { get; private set; } =
        initialUser ?? CurrentUserState.Anonymous;

    public event EventHandler? CurrentUserChanged;

    public void SetCurrentUser(CurrentUserState user)
    {
        CurrentUser = user;
        CurrentUserChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class TestSupportNavigationState(
    SupportNavigationStatus initialStatus = SupportNavigationStatus.Inactive) :
    ISupportNavigationState
{
    public SupportNavigationStatus Status { get; private set; } = initialStatus;

    public event EventHandler? StateChanged;

    public void SetStatus(SupportNavigationStatus status)
    {
        Status = status;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed class TestShellExtensionSlots(
    RenderFragment? recruiterNotifications = null,
    RenderFragment? supportSessionBanner = null) : IShellExtensionSlots
{
    public RenderFragment? RecruiterNotifications { get; } = recruiterNotifications;

    public RenderFragment? SupportSessionBanner { get; } = supportSessionBanner;
}
