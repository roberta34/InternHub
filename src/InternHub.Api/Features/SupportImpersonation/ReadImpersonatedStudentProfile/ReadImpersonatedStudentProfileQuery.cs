using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;

public sealed record ReadImpersonatedStudentProfileQuery(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    Guid? RequestedStudentId = null,
    string HttpMethod = "GET",
    string? SpoofedHeaderName = null);
