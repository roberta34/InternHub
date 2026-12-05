using Microsoft.AspNetCore.Components;

namespace InternHub.Web.Shell.Extensions;

public interface IShellExtensionSlots
{
    RenderFragment? RecruiterNotifications { get; }

    RenderFragment? SupportSessionBanner { get; }
}
