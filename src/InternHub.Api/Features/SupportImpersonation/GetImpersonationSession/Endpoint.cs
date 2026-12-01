using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet(
                "/support/impersonation/sessions/current",
                async (
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IGetImpersonationSessionHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleCurrentAsync(
                        new GetCurrentImpersonationSessionQuery(user, spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);

        api.MapGet(
                "/support/impersonation/sessions/{opaqueSessionId}",
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IGetImpersonationSessionHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleByIdAsync(
                        new GetImpersonationSessionByIdQuery(user, opaqueSessionId, spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);
    }
}
