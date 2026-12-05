using System.Security.Claims;
using InternHub.Api.Features.InternshipCandidacies.RecruiterAccess;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.AIInsights;

internal sealed class ClaimsPrincipalInsightsAccessGuard(
    IRecruiterAccessGuard recruiterGuard,
    IImpersonationActorGuard adminGuard) : IInsightsAccessGuard
{
    public async Task<ResultStatus> ResolveAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (user is null || !user.Identities.Any(identity => identity.IsAuthenticated))
        {
            return ResultStatus.Unauthorized;
        }

        var role = AiInsightsAuthorization.GetReaderRole(user);
        if (role == AiInsightsAuthorization.AdminRole)
        {
            return adminGuard.ResolveAuthenticatedAdmin(user).Status == ImpersonationActorStatus.Authorized
                ? ResultStatus.Success
                : ResultStatus.Forbidden;
        }

        if (role == AiInsightsAuthorization.RecruiterRole)
        {
            var access = await recruiterGuard.ResolveAuthenticatedRecruiterAsync(user, cancellationToken);
            return access.IsAuthorized ? ResultStatus.Success : ResultStatus.Forbidden;
        }

        return ResultStatus.Forbidden;
    }
}
