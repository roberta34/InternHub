using System.Security.Claims;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet(
                "/ai/insights/skill-gaps",
                async (
                    ClaimsPrincipal user,
                    string? fromDate,
                    string? toDate,
                    IGetSkillGapInsightsHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(
                        new GetSkillGapInsightsQuery(user, fromDate, toDate),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(AiInsightsAuthorization.ReaderPolicyName);
}
