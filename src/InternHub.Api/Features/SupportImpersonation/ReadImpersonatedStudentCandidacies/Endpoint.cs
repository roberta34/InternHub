using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.DenyImpersonatedWrite;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;

public static class Endpoint
{
    private static readonly string[] ForbiddenWriteMethods = ["POST", "PUT", "PATCH", "DELETE"];

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet(
                "/support/impersonation/sessions/{opaqueSessionId}/student-candidacies",
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IReadImpersonatedStudentCandidaciesHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleAsync(
                        new ReadImpersonatedStudentCandidaciesQuery(
                            user,
                            opaqueSessionId,
                            httpContext.Request.Method,
                            spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);

        api.MapMethods(
                "/support/impersonation/sessions/{opaqueSessionId}/student-candidacies",
                ForbiddenWriteMethods,
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IDenyImpersonatedWriteHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleAsync(
                        new DenyImpersonatedWriteCommand(
                            user,
                            opaqueSessionId,
                            SupportImpersonationOperation.CreateCandidacy,
                            httpContext.Request.Method,
                            spoofedHeader),
                        cancellationToken);

                    return result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);
    }
}
