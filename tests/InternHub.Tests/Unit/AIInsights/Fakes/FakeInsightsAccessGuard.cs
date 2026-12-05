using System.Security.Claims;
using InternHub.Api.Features.AIInsights;
using InternHub.Api.Features.Shared;

namespace InternHub.Tests.Unit.AIInsights.Fakes;

internal sealed class FakeInsightsAccessGuard(ResultStatus result) : IInsightsAccessGuard
{
    public int CallCount { get; private set; }
    public ClaimsPrincipal? LastUser { get; private set; }

    public static FakeInsightsAccessGuard Authorized() => new(ResultStatus.Success);

    public static FakeInsightsAccessGuard Unauthorized() => new(ResultStatus.Unauthorized);

    public static FakeInsightsAccessGuard Forbidden() => new(ResultStatus.Forbidden);

    public Task<ResultStatus> ResolveAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        LastUser = user;
        return Task.FromResult(result);
    }
}
