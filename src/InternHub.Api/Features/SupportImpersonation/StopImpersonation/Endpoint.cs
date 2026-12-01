using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.StopImpersonation;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapPost(
                "/support/impersonation/sessions/{opaqueSessionId}/stop",
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IStopImpersonationHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleStopAsync(
                        new StopImpersonationCommand(user, opaqueSessionId, spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);

        api.MapPost(
                "/support/impersonation/sessions/{opaqueSessionId}/revoke",
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IStopImpersonationHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    RevokeImpersonationRequest? request = null;
                    if (httpContext.Request.HasJsonContentType()
                        && (httpContext.Request.ContentLength is null || httpContext.Request.ContentLength > 0))
                    {
                        request = await httpContext.Request.ReadFromJsonAsync<RevokeImpersonationRequest>(
                            cancellationToken);
                    }

                    var result = await handler.HandleRevokeAsync(
                        new RevokeImpersonationCommand(
                            user,
                            opaqueSessionId,
                            request?.Reason,
                            spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);
    }
}
