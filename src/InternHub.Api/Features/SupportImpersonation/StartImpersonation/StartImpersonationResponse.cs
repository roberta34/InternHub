using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public sealed record StartImpersonationResponse(
    Guid SessionId,
    string OpaqueSessionId,
    Guid ActorId,
    Guid SubjectId,
    string Reason,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc,
    ImpersonationSessionStatus Status,
    bool IsReadOnly);
