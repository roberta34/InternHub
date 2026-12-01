using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.DenyImpersonatedWrite;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;

public static class Endpoint
{
    private static readonly string[] ForbiddenWriteMethods = ["POST", "PUT", "PATCH", "DELETE"];

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet(
                "/support/impersonation/sessions/{opaqueSessionId}/student-profile",
                async (
                    string opaqueSessionId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IReadImpersonatedStudentProfileHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleAsync(
                        new ReadImpersonatedStudentProfileQuery(
                            user,
                            opaqueSessionId,
                            RequestedStudentId: null,
                            httpContext.Request.Method,
                            spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);

        api.MapGet(
                "/support/impersonation/sessions/{opaqueSessionId}/students/{studentId:guid}/profile",
                async (
                    string opaqueSessionId,
                    Guid studentId,
                    ClaimsPrincipal user,
                    HttpContext httpContext,
                    IReadImpersonatedStudentProfileHandler handler,
                    CancellationToken cancellationToken) =>
                {
                    var spoofedHeader = SpoofedHeaderDetector.DetectForbiddenHeader(
                        httpContext.Request.Headers);

                    var result = await handler.HandleAsync(
                        new ReadImpersonatedStudentProfileQuery(
                            user,
                            opaqueSessionId,
                            studentId,
                            httpContext.Request.Method,
                            spoofedHeader),
                        cancellationToken);

                    return result.Status == ResultStatus.Success
                        ? Results.Ok(result.Value)
                        : result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);

        api.MapMethods(
                "/support/impersonation/sessions/{opaqueSessionId}/student-profile",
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
                            SupportImpersonationOperation.UpdateStudent,
                            httpContext.Request.Method,
                            spoofedHeader),
                        cancellationToken);

                    return result.ToFailure();
                })
            .RequireAuthorization(ImpersonationSecurityConstants.AdminPolicyName);
    }
}
