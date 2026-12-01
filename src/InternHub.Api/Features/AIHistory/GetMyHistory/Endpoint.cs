using System.Security.Claims;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.GetMyHistory;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapGet(
                "/ai-history",
                async (
                    ClaimsPrincipal user,
                    IGetMyHistoryHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(
                        new GetMyHistoryQuery(user),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization();
}
