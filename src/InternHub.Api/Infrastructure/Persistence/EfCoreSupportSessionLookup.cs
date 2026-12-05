using InternHub.Api.Features.SupportImpersonation.Domain;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Persistence;

/// <summary>
/// Read-only view over the existing ImpersonationSessions table. A session is active for a
/// student when it has that student as subject, status Active and has not reached ExpiresAtUtc,
/// the same rule the impersonation store uses for an active, non-expired session.
/// </summary>
public sealed class EfCoreSupportSessionLookup(
    InternHubDbContext db,
    TimeProvider timeProvider) : ISupportSessionLookup
{
    public Task<bool> HasActiveSessionForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        return db.Set<ImpersonationSession>()
            .AsNoTracking()
            .AnyAsync(
                session =>
                    session.SubjectStudentId == studentId &&
                    session.Status == ImpersonationSessionStatus.Active &&
                    session.ExpiresAtUtc > nowUtc,
                cancellationToken);
    }
}
