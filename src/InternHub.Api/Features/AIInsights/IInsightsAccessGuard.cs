using System.Security.Claims;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIInsights;

public interface IInsightsAccessGuard
{
    Task<ResultStatus> ResolveAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default);
}
