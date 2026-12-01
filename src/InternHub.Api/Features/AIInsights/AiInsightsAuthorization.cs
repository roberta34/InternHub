using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace InternHub.Api.Features.AIInsights;

public static class AiInsightsAuthorization
{
    public const string ReaderPolicyName = "AiInsightsReader";

    private const string RecruiterRole = "Recruiter";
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

    // aceleasi reguli ca la guard-ul de recruiter: rol Recruiter, si niciodata amestecat cu Student
    public static bool IsInsightsReader(ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return false;
        }

        var roles = user.Identities
            .Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.Claims
                .Where(claim => IsRoleClaim(claim, identity))
                .Select(claim => claim.Value))
            .ToArray();

        return roles.Any(role => string.Equals(role, RecruiterRole, StringComparison.OrdinalIgnoreCase))
            && !roles.Any(role => string.Equals(role, StudentRole, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsRoleClaim(Claim claim, ClaimsIdentity identity) =>
        string.Equals(claim.Type, ClaimTypes.Role, StringComparison.OrdinalIgnoreCase)
        || string.Equals(claim.Type, RoleClaimType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(claim.Type, identity.RoleClaimType, StringComparison.OrdinalIgnoreCase);
}
