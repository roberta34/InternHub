using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

public sealed record ImpersonationSessionStatusResponse(
    Guid SessionId,
    string OpaqueSessionId,
    Guid ActorId,
    Guid SubjectId,
    string Reason,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? EndedAtUtc,
    ImpersonationSessionStatus Status,
    string? RevocationReason,
    bool IsReadOnly);
