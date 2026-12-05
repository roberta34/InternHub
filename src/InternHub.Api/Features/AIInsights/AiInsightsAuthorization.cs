using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace InternHub.Api.Features.AIInsights;

public static class AiInsightsAuthorization
{
    public const string ReaderPolicyName = "AiInsightsReader";

    internal const string RecruiterRole = "Recruiter";
    internal const string AdminRole = "Admin";
    private const string StudentRole = "Student";
    private const string RoleClaimType = "role";

    public static void AddReaderPolicy(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy(
            ReaderPolicyName,
            policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => IsInsightsReader(context.User)));
    }

    public static bool IsInsightsReader(ClaimsPrincipal? user) => GetReaderRole(user) is not null;

    internal static string? GetReaderRole(ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return null;
        }

        var roles = user.Identities
            .Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.Claims
                .Where(claim => IsRoleClaim(claim, identity))
                .Select(claim => claim.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var hasRecruiterRole = roles.Contains(RecruiterRole);
        var hasAdminRole = roles.Contains(AdminRole);
        if (roles.Contains(StudentRole) || hasRecruiterRole == hasAdminRole)
        {
            return null;
        }

        return hasRecruiterRole ? RecruiterRole : AdminRole;
    }

    private static bool IsRoleClaim(Claim claim, ClaimsIdentity identity) =>
        string.Equals(claim.Type, ClaimTypes.Role, StringComparison.OrdinalIgnoreCase)
        || string.Equals(claim.Type, RoleClaimType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(claim.Type, identity.RoleClaimType, StringComparison.OrdinalIgnoreCase);
}
