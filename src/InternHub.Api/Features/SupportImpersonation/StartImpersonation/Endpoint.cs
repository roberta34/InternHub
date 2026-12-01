using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost(
                "/support/impersonation/sessions",
                async (
                    StartImpersonationRequest request,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IStartImpersonationHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleAsync(
                        new StartImpersonationCommand(
                            user,
                            request.SubjectId,
                            request.Reason,
                            request.DurationMinutes,
                            spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Created(
                            $"/api/v1/support/impersonation/sessions/{result.Value!.OpaqueSessionId}",
                            result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);
}
