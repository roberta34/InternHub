using Microsoft.AspNetCore.Components;

namespace InternHub.Web.Shell.Extensions;

public sealed class EmptyShellExtensionSlots : IShellExtensionSlots
{
    public RenderFragment? RecruiterNotifications => null;

    public RenderFragment? SupportSessionBanner => null;
}
