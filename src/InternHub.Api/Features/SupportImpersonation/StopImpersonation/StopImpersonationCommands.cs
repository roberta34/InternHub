using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.StopImpersonation;

public sealed record StopImpersonationCommand(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    string? SpoofedHeaderName = null);

public sealed record RevokeImpersonationRequest(string? Reason = null);

public sealed record RevokeImpersonationCommand(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    string? Reason = null,
    string? SpoofedHeaderName = null);
