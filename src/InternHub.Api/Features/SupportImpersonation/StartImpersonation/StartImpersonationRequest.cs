namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public sealed record StartImpersonationRequest(
    Guid SubjectId,
    string? Reason,
    int? DurationMinutes = null);
