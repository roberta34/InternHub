using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;

public sealed record ReadImpersonatedStudentCandidaciesQuery(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    string HttpMethod = "GET",
    string? SpoofedHeaderName = null);
