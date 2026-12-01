using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.Security;

public enum ImpersonationSessionStartStatus
{
    Started = 0,
    ActiveSessionAlreadyExists = 1
}

public sealed record ImpersonationSessionStartResult(
    ImpersonationSessionStartStatus Status,
    Guid? ExistingActiveSessionId = null);

public enum ImpersonationSessionTransitionKind
{
    Stop = 0,
    Revoke = 1,
    Expire = 2
}

public enum ImpersonationSessionTransitionStatus
{
    Transitioned = 0,
    NotFound = 1,
    InvalidState = 2
}

public sealed record ImpersonationSessionTransitionResult(
    ImpersonationSessionTransitionStatus Status,
    ImpersonationSession? Session);

public interface IImpersonationSessionStore
{
    Task AddAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically guarantees at most one active impersonation session per actor and persists
    /// the new session together with its required start audit record. If audit persistence fails,
    /// no active session may remain persisted.
    /// </summary>
    Task<ImpersonationSessionStartResult> TryStartWithAuditAsync(
        ImpersonationSession session,
        ImpersonationAuditRecord startAuditRecord,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically transitions a persisted impersonation session (Stop, Revoke, or Expire)
    /// and persists its required audit record. If audit persistence fails, the session state
    /// remains unchanged.
    /// </summary>
    Task<ImpersonationSessionTransitionResult> TryTransitionWithAuditAsync(
        string opaqueSessionId,
        ImpersonationSessionTransitionKind transition,
        DateTime nowUtc,
        string? revocationReason = null,
        CancellationToken cancellationToken = default);

    Task<ImpersonationSession?> FindByOpaqueIdAsync(
        string opaqueSessionId,
        CancellationToken cancellationToken = default);

    Task<ImpersonationSession?> FindActiveByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default);
}
