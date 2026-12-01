using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public sealed record StartImpersonationCommand(
    ClaimsPrincipal User,
    Guid SubjectId,
    string? Reason,
    int? DurationMinutes = null,
    string? SpoofedHeaderName = null);
