using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class EfCoreImpersonationAuditStore(DbContext db) : IImpersonationAuditStore
{
    internal bool UsesSameDbContext(DbContext other) => ReferenceEquals(db, other);

    public async Task AppendAsync(
        ImpersonationAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        cancellationToken.ThrowIfCancellationRequested();

        db.Set<ImpersonationAuditRecord>().Add(record);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImpersonationAuditRecord>> GetBySessionIdAsync(
        Guid impersonationSessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await db.Set<ImpersonationAuditRecord>()
            .AsNoTracking()
            .Where(record => record.ImpersonationSessionId == impersonationSessionId)
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImpersonationAuditRecord>> GetByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await db.Set<ImpersonationAuditRecord>()
            .AsNoTracking()
            .Where(record => record.ActorId == actorId)
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImpersonationAuditRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await db.Set<ImpersonationAuditRecord>()
            .AsNoTracking()
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToListAsync(cancellationToken);
    }
}
