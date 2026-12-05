using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;

namespace InternHub.Web.Shell.Support;

public static class SupportNavigationStateExtensions
{
    public static bool IsRestricted(this ISupportNavigationState state) =>
        state.Status is SupportNavigationStatus.Active or SupportNavigationStatus.Reconnecting;

    public static bool CanNavigateTo(
        this ISupportNavigationState state,
        CurrentUserState user,
        string route) =>
        !user.IsAuthenticated ||
        user.Role != UserRole.Admin ||
        !state.IsRestricted() ||
        NavigationDefinitions.IsSupportRoute(route);
}
