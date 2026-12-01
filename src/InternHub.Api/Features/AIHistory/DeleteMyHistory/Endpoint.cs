using System.Security.Claims;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.DeleteMyHistory;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapDelete(
                "/ai-history",
                async (
                    ClaimsPrincipal user,
                    IDeleteMyHistoryHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var result = await handler.HandleAsync(
                        new DeleteMyHistoryCommand(user),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.NoContent()
                        : result.ToFailure();
                })
            .RequireAuthorization();
}
