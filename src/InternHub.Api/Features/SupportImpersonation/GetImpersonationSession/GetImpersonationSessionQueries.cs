using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

public sealed record GetCurrentImpersonationSessionQuery(
    ClaimsPrincipal User,
    string? SpoofedHeaderName = null);

public sealed record GetImpersonationSessionByIdQuery(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    string? SpoofedHeaderName = null);
