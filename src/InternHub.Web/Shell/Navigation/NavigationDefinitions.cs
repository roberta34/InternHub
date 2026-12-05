using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Support;

namespace InternHub.Web.Shell.Navigation;

public static class NavigationDefinitions
{
    private static readonly IReadOnlyList<NavigationItem> StudentItems =
    [
        new("Find internships", AppRoutes.StudentInternships),
        new("Applications", AppRoutes.StudentApplications),
        new("CV feedback", AppRoutes.StudentCvFeedback),
        new("Evaluation history", AppRoutes.StudentEvaluationHistory),
        new("Profile", AppRoutes.StudentProfile)
    ];

    private static readonly IReadOnlyList<NavigationItem> RecruiterItems =
    [
        new("Internship postings", AppRoutes.RecruiterInternshipPostings),
        new("Application review", AppRoutes.RecruiterApplicationReview),
        new("Skill-gap insights", AppRoutes.RecruiterSkillGapInsights),
        new("Notifications", AppRoutes.RecruiterNotifications)
    ];

    private static readonly IReadOnlyList<NavigationItem> AdminItems =
    [
        new("Skill-gap insights", AppRoutes.AdminSkillGapInsights),
        new("Support sessions", AppRoutes.AdminSupportSessions),
        new("Students", AppRoutes.AdminStudents)
    ];

    private static readonly IReadOnlyList<NavigationItem> SupportItems =
    [
        new("Support profile", AppRoutes.AdminSupportProfile),
        new("Applications", AppRoutes.AdminSupportApplications)
    ];

    private static readonly IReadOnlyList<NavigationItem> AnonymousItems = [];

    private static readonly IReadOnlyList<(UserRole Role, string Route)> RoleRoutes =
    [
        .. StudentItems.Select(item => (UserRole.Student, item.Route)),
        (UserRole.Student, AppRoutes.StudentLanding),
        .. RecruiterItems.Select(item => (UserRole.Recruiter, item.Route)),
        (UserRole.Recruiter, AppRoutes.RecruiterLanding),
        .. AdminItems.Select(item => (UserRole.Admin, item.Route)),
        (UserRole.Admin, AppRoutes.AdminLanding),
        .. SupportItems.Select(item => (UserRole.Admin, item.Route))
    ];

    private static readonly IReadOnlyList<NavigationItem> LandingItems =
    [
        new("Offers", AppRoutes.StudentLanding),
        new("Internship postings", AppRoutes.RecruiterLanding),
        new("Skill-gap insights", AppRoutes.AdminLanding)
    ];

    private static readonly IReadOnlyList<NavigationItem> KnownFeatureItems =
    [
        .. StudentItems,
        .. RecruiterItems,
        .. AdminItems,
        .. SupportItems,
        .. LandingItems
    ];

    public static IReadOnlyList<NavigationItem> ForRole(UserRole? role) => role switch
    {
        UserRole.Student => StudentItems,
        UserRole.Recruiter => RecruiterItems,
        UserRole.Admin => AdminItems,
        _ => AnonymousItems
    };

    public static IReadOnlyList<NavigationItem> ForUser(
        CurrentUserState user,
        ISupportNavigationState supportNavigationState)
    {
        if (!user.IsAuthenticated)
        {
            return AnonymousItems;
        }

        if (user.Role == UserRole.Admin && supportNavigationState.IsRestricted())
        {
            return SupportItems;
        }

        return ForRole(user.Role);
    }

    public static bool TryGetKnownFeatureRoute(string route, out NavigationItem? item)
    {
        var normalizedRoute = NormalizeRoute(route);
        item = KnownFeatureItems.FirstOrDefault(candidate =>
            string.Equals(candidate.Route, normalizedRoute, StringComparison.OrdinalIgnoreCase));
        return item is not null;
    }

    public static bool IsSupportRoute(string route)
    {
        var normalizedRoute = NormalizeRoute(route);
        return SupportItems.Any(item =>
            string.Equals(item.Route, normalizedRoute, StringComparison.OrdinalIgnoreCase));
    }

    public static bool CanAccessKnownFeatureRoute(CurrentUserState user, string route)
    {
        if (!user.IsAuthenticated || user.Role is null)
        {
            return false;
        }

        var normalizedRoute = NormalizeRoute(route);
        return RoleRoutes.Any(candidate =>
            candidate.Role == user.Role &&
            string.Equals(candidate.Route, normalizedRoute, StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeRoute(string route)
    {
        ArgumentNullException.ThrowIfNull(route);

        var path = route.Split('?', '#')[0].Trim('/');
        return path.Length == 0 ? AppRoutes.Home : $"/{path}";
    }
}
