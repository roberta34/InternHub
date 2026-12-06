using InternHub.Web.Shell.Navigation;

namespace InternHub.Web.Shell.Authentication;

public static class AuthenticationUiNavigation
{
    public static string LandingRouteFor(UserRole? role) => role switch
    {
        UserRole.Student => AppRoutes.StudentLanding,
        UserRole.Recruiter => AppRoutes.RecruiterLanding,
        UserRole.Admin => AppRoutes.AdminLanding,
        _ => AppRoutes.Home
    };

    public static bool TryGetSafeReturnUrl(
        string? returnUrl,
        string baseAddress,
        out string safeReturnUrl)
    {
        safeReturnUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(returnUrl) ||
            !returnUrl.StartsWith('/', StringComparison.Ordinal) ||
            returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.Contains('\\') ||
            returnUrl.Any(char.IsControl) ||
            !Uri.TryCreate(baseAddress, UriKind.Absolute, out var baseUri) ||
            !Uri.TryCreate(baseUri, returnUrl, out var destination) ||
            !HasSameOrigin(baseUri, destination))
        {
            return false;
        }

        var basePath = baseUri.AbsolutePath.EndsWith('/', StringComparison.Ordinal)
            ? baseUri.AbsolutePath
            : baseUri.AbsolutePath + '/';
        if (!destination.AbsolutePath.StartsWith(basePath, StringComparison.Ordinal))
        {
            return false;
        }

        var relativePath = destination.AbsolutePath[basePath.Length..].Trim('/');
        if (string.Equals(relativePath, "sign-in", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(relativePath, "register", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        safeReturnUrl = destination.ToString();
        return true;
    }

    private static bool HasSameOrigin(Uri expected, Uri target) =>
        string.Equals(expected.Scheme, target.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(expected.Host, target.Host, StringComparison.OrdinalIgnoreCase) &&
        expected.Port == target.Port;
}
