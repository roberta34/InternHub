using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class EfCoreImpersonationSessionStore(
    DbContext db,
    IImpersonationAuditStore? auditStore = null) : IImpersonationSessionStore
{
    private const int MaximumAttempts = 3;
    private const int RetryDelayMilliseconds = 25;
    private const int SqliteConstraintErrorCode = 19;
    private const int SqliteUniqueConstraintExtendedErrorCode = 2067;
    private const int SqliteBusyErrorCode = 5;
    private const int SqliteLockedErrorCode = 6;

    public async Task AddAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        db.Set<ImpersonationSession>().Add(session);
        await db.SaveChangesAsync(cancellationToken);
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

        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            db.ChangeTracker.Clear();

            try
            {
                return await TryStartAttemptAsync(
                    session,
                    startAuditRecord,
                    nowUtc,
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (IsSqliteUniqueConstraint(exception))
            {
                db.ChangeTracker.Clear();

                try
                {
                    var existingActive = await FindActiveNonExpiredAsync(
                        session.ActorId,
                        nowUtc,
                        cancellationToken);

                    if (existingActive is not null)
                    {
                        return new ImpersonationSessionStartResult(
                            ImpersonationSessionStartStatus.ActiveSessionAlreadyExists,
                            existingActive.Id);
                    }
                }
                catch (Exception verificationException) when (IsSqliteContention(verificationException))
                {
                    if (attempt == MaximumAttempts)
                    {
                        throw CreateContentionException(verificationException);
                    }

                    await Task.Delay(RetryDelayMilliseconds, cancellationToken);
                    continue;
                }

                throw;
            }
            catch (Exception exception) when (IsSqliteContention(exception))
            {
                db.ChangeTracker.Clear();

                if (attempt == MaximumAttempts)
                {
                    throw CreateContentionException(exception);
                }

                await Task.Delay(RetryDelayMilliseconds, cancellationToken);
            }
        }

        throw new InvalidOperationException("Impersonation session creation retries were exhausted.");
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

        var trimmedOpaqueId = opaqueSessionId.Trim();

        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            db.ChangeTracker.Clear();

            try
            {
                return await TryTransitionAttemptAsync(
                    trimmedOpaqueId,
                    transition,
                    nowUtc,
                    revocationReason,
                    cancellationToken);
            }
            catch (DbUpdateConcurrencyException exception)
            {
                db.ChangeTracker.Clear();

                if (attempt == MaximumAttempts)
                {
                    throw new InvalidOperationException(
                        "Impersonation session was modified concurrently during lifecycle transition.",
                        exception);
                }

                await Task.Delay(RetryDelayMilliseconds, cancellationToken);
            }
            catch (Exception exception) when (IsSqliteContention(exception))
            {
                db.ChangeTracker.Clear();

                if (attempt == MaximumAttempts)
                {
                    throw CreateContentionException(exception);
                }

                await Task.Delay(RetryDelayMilliseconds, cancellationToken);
            }
        }

        throw new InvalidOperationException("Impersonation session transition retries were exhausted.");
    }

    public Task<ImpersonationSession?> FindByOpaqueIdAsync(
        string opaqueSessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(opaqueSessionId))
        {
            return Task.FromResult<ImpersonationSession?>(null);
        }

        return db.Set<ImpersonationSession>()
            .SingleOrDefaultAsync(
                session => session.OpaqueSessionId == opaqueSessionId,
                cancellationToken);
    }

    public Task<ImpersonationSession?> FindActiveByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (actorId == Guid.Empty)
        {
            return Task.FromResult<ImpersonationSession?>(null);
        }

        return db.Set<ImpersonationSession>()
            .Where(session =>
                session.ActorId == actorId &&
                session.Status == ImpersonationSessionStatus.Active)
            .OrderByDescending(session => session.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task UpdateAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        var entry = db.Entry(session);
        if (entry.State == EntityState.Detached)
        {
            db.Set<ImpersonationSession>().Update(session);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<ImpersonationSessionStartResult> TryStartAttemptAsync(
        ImpersonationSession session,
        ImpersonationAuditRecord startAuditRecord,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var sharesAuditDbContext = auditStore is null
            || (auditStore is EfCoreImpersonationAuditStore efAuditStore
                && efAuditStore.UsesSameDbContext(db));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var activeSessions = await db.Set<ImpersonationSession>()
            .Where(existing =>
                existing.ActorId == session.ActorId &&
                existing.Status == ImpersonationSessionStatus.Active)
            .ToListAsync(cancellationToken);

        var expiredAuditRecords = new List<ImpersonationAuditRecord>();

        foreach (var existing in activeSessions)
        {
            if (existing.MarkExpired(nowUtc))
            {
                var expiredAudit = ImpersonationAuditRecord.Create(
                    existing.ActorId,
                    existing.SubjectId,
                    existing.Id,
                    ImpersonationAuditActions.SessionExpire,
                    "Impersonation session expired automatically.",
                    ImpersonationAuditOutcome.Expired,
                    nowUtc);

                expiredAuditRecords.Add(expiredAudit);

                if (sharesAuditDbContext)
                {
                    db.Set<ImpersonationAuditRecord>().Add(expiredAudit);
                }
            }
            else if (existing.IsActiveAt(nowUtc))
            {
                return new ImpersonationSessionStartResult(
                    ImpersonationSessionStartStatus.ActiveSessionAlreadyExists,
                    existing.Id);
            }
        }

        if (expiredAuditRecords.Count > 0)
        {
            // Flush expired status updates before inserting the new Active session so the
            // partial unique index (Status = 'Active') releases the actor slot.
            await db.SaveChangesAsync(cancellationToken);

            if (!sharesAuditDbContext && auditStore is not null)
            {
                foreach (var expiredAudit in expiredAuditRecords)
                {
                    await auditStore.AppendAsync(expiredAudit, cancellationToken);
                }
            }
        }

        db.Set<ImpersonationSession>().Add(session);

        if (sharesAuditDbContext)
        {
            db.Set<ImpersonationAuditRecord>().Add(startAuditRecord);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ImpersonationSessionStartResult(ImpersonationSessionStartStatus.Started);
        }

        await db.SaveChangesAsync(cancellationToken);
        await auditStore!.AppendAsync(startAuditRecord, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ImpersonationSessionStartResult(ImpersonationSessionStartStatus.Started);
    }

    private async Task<ImpersonationSessionTransitionResult> TryTransitionAttemptAsync(
        string opaqueSessionId,
        ImpersonationSessionTransitionKind transition,
        DateTime nowUtc,
        string? revocationReason,
        CancellationToken cancellationToken)
    {
        var sharesAuditDbContext = auditStore is null
            || (auditStore is EfCoreImpersonationAuditStore efAuditStore
                && efAuditStore.UsesSameDbContext(db));

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var session = await db.Set<ImpersonationSession>()
            .SingleOrDefaultAsync(
                existing => existing.OpaqueSessionId == opaqueSessionId,
                cancellationToken);

        if (session is null)
        {
            return new ImpersonationSessionTransitionResult(
                ImpersonationSessionTransitionStatus.NotFound,
                Session: null);
        }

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

        var auditRecord = CreateTransitionAuditRecord(session, transition, nowUtc);

        if (sharesAuditDbContext)
        {
            db.Set<ImpersonationAuditRecord>().Add(auditRecord);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new ImpersonationSessionTransitionResult(
                ImpersonationSessionTransitionStatus.Transitioned,
                session);
        }

        await db.SaveChangesAsync(cancellationToken);
        await auditStore!.AppendAsync(auditRecord, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ImpersonationSessionTransitionResult(
            ImpersonationSessionTransitionStatus.Transitioned,
            session);
    }

    private static ImpersonationAuditRecord CreateTransitionAuditRecord(
        ImpersonationSession session,
        ImpersonationSessionTransitionKind transition,
        DateTime nowUtc) => transition switch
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

    private Task<ImpersonationSession?> FindActiveNonExpiredAsync(
        Guid actorId,
        DateTime nowUtc,
        CancellationToken cancellationToken) =>
        db.Set<ImpersonationSession>()
            .AsNoTracking()
            .Where(existing =>
                existing.ActorId == actorId &&
                existing.Status == ImpersonationSessionStatus.Active &&
                existing.ExpiresAtUtc > nowUtc)
            .OrderByDescending(existing => existing.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    private static bool IsSqliteUniqueConstraint(DbUpdateException exception) =>
        exception.InnerException is SqliteException sqliteException &&
        sqliteException.SqliteErrorCode == SqliteConstraintErrorCode &&
        sqliteException.SqliteExtendedErrorCode == SqliteUniqueConstraintExtendedErrorCode;

    private static bool IsSqliteContention(Exception exception)
    {
        var sqliteException = exception switch
        {
            SqliteException direct => direct,
            DbUpdateException { InnerException: SqliteException inner } => inner,
            _ => null
        };

        return sqliteException is
            {
                SqliteErrorCode: SqliteBusyErrorCode or SqliteLockedErrorCode
            };
    }

    private static InvalidOperationException CreateContentionException(Exception exception) =>
        new(
            "SQLite remained busy or locked after the maximum impersonation session creation retries.",
            exception);
}
