using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.Security;

/// <summary>
/// Append-only verifiable audit store for support impersonation activity.
/// Intentionally exposes no update or delete operations.
/// </summary>
public interface IImpersonationAuditStore
{
    Task AppendAsync(
        ImpersonationAuditRecord record,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImpersonationAuditRecord>> GetBySessionIdAsync(
        Guid impersonationSessionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImpersonationAuditRecord>> GetByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImpersonationAuditRecord>> GetAllAsync(
        CancellationToken cancellationToken = default);
}
