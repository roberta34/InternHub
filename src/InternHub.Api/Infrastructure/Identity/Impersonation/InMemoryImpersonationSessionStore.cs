using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Thread-safe default in-memory session store used when EF Core persistence has not yet been
/// wired into the shared InternHubDbContext by P1.
/// </summary>
public sealed class InMemoryImpersonationSessionStore(
    IImpersonationAuditStore? auditStore = null) : IImpersonationSessionStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, ImpersonationSession> _sessionsByOpaqueId = new(StringComparer.Ordinal);

    public async Task AddAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_sessionsByOpaqueId.TryAdd(session.OpaqueSessionId, session))
            {
                throw new InvalidOperationException("Duplicate opaque impersonation session identifier.");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ImpersonationSessionStartResult> TryStartWithAuditAsync(
        ImpersonationSession session,
        ImpersonationAuditRecord startAuditRecord,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(startAuditRecord);
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var existingActives = _sessionsByOpaqueId.Values
                .Where(existing =>
                    existing.ActorId == session.ActorId &&
                    existing.Status == ImpersonationSessionStatus.Active)
                .ToArray();

            foreach (var existing in existingActives)
            {
                if (existing.MarkExpired(nowUtc))
                {
                    if (auditStore is not null)
                    {
                        await auditStore.AppendAsync(
                            ImpersonationAuditRecord.Create(
                                existing.ActorId,
                                existing.SubjectId,
                                existing.Id,
                                ImpersonationAuditActions.SessionExpire,
                                "Impersonation session expired automatically.",
                                ImpersonationAuditOutcome.Expired,
                                nowUtc),
                            cancellationToken);
                    }
                }
                else if (existing.IsActiveAt(nowUtc))
                {
                    return new ImpersonationSessionStartResult(
                        ImpersonationSessionStartStatus.ActiveSessionAlreadyExists,
                        existing.Id);
                }
            }

            if (!_sessionsByOpaqueId.TryAdd(session.OpaqueSessionId, session))
            {
                throw new InvalidOperationException("Duplicate opaque impersonation session identifier.");
            }

            try
            {
                if (auditStore is not null)
                {
                    await auditStore.AppendAsync(startAuditRecord, cancellationToken);
                }
            }
            catch
            {
                _sessionsByOpaqueId.Remove(session.OpaqueSessionId);
                throw;
            }

            return new ImpersonationSessionStartResult(ImpersonationSessionStartStatus.Started);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ImpersonationSessionTransitionResult> TryTransitionWithAuditAsync(
        string opaqueSessionId,
        ImpersonationSessionTransitionKind transition,
        DateTime nowUtc,
        string? revocationReason = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(opaqueSessionId))
        {
            return new ImpersonationSessionTransitionResult(
                ImpersonationSessionTransitionStatus.NotFound,
                Session: null);
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_sessionsByOpaqueId.TryGetValue(opaqueSessionId.Trim(), out var session))
            {
                return new ImpersonationSessionTransitionResult(
                    ImpersonationSessionTransitionStatus.NotFound,
                    Session: null);
            }

            var snapshot = session.CaptureSnapshot();

            var transitioned = transition switch
            {
                ImpersonationSessionTransitionKind.Stop => session.Stop(nowUtc),
                ImpersonationSessionTransitionKind.Revoke => session.Revoke(nowUtc, revocationReason),
                ImpersonationSessionTransitionKind.Expire => session.MarkExpired(nowUtc),
                _ => throw new ArgumentOutOfRangeException(nameof(transition), "Unknown session transition.")
            };

            if (!transitioned)
            {
                return new ImpersonationSessionTransitionResult(
                    ImpersonationSessionTransitionStatus.InvalidState,
                    session);
            }

            var auditRecord = transition switch
            {
                ImpersonationSessionTransitionKind.Stop => ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SessionStop,
                    "Impersonation session stopped by actor.",
                    ImpersonationAuditOutcome.Allowed,
                    nowUtc),
                ImpersonationSessionTransitionKind.Revoke => ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SessionRevoke,
                    session.RevocationReason ?? "Impersonation session revoked.",
                    ImpersonationAuditOutcome.Revoked,
                    nowUtc),
                ImpersonationSessionTransitionKind.Expire => ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SessionExpire,
                    "Impersonation session expired automatically.",
                    ImpersonationAuditOutcome.Expired,
                    nowUtc),
                _ => throw new ArgumentOutOfRangeException(nameof(transition), "Unknown session transition.")
            };

            try
            {
                if (auditStore is not null)
                {
                    await auditStore.AppendAsync(auditRecord, cancellationToken);
                }
            }
            catch
            {
                session.RestoreSnapshot(snapshot);
                throw;
            }

            return new ImpersonationSessionTransitionResult(
                ImpersonationSessionTransitionStatus.Transitioned,
                session);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ImpersonationSession?> FindByOpaqueIdAsync(
        string opaqueSessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(opaqueSessionId))
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _sessionsByOpaqueId.TryGetValue(opaqueSessionId, out var session);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ImpersonationSession?> FindActiveByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (actorId == Guid.Empty)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _sessionsByOpaqueId.Values
                .Where(session =>
                    session.ActorId == actorId &&
                    session.Status == ImpersonationSessionStatus.Active)
                .OrderByDescending(session => session.CreatedAtUtc)
                .FirstOrDefault();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            _sessionsByOpaqueId[session.OpaqueSessionId] = session;
        }
        finally
        {
            _gate.Release();
        }
    }
}
