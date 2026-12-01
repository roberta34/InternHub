using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Thread-safe append-only default in-memory audit store used when EF Core persistence has not yet
/// been wired into the shared InternHubDbContext by P1.
/// </summary>
public sealed class InMemoryImpersonationAuditStore : IImpersonationAuditStore
{
    private readonly Lock _gate = new();
    private readonly List<ImpersonationAuditRecord> _records = [];

    public Task AppendAsync(
        ImpersonationAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _records.Add(record);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetBySessionIdAsync(
        Guid impersonationSessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            IReadOnlyList<ImpersonationAuditRecord> result = _records
                .Where(record => record.ImpersonationSessionId == impersonationSessionId)
                .OrderBy(record => record.OccurredAtUtc)
                .ThenBy(record => record.Id)
                .ToArray();

            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            IReadOnlyList<ImpersonationAuditRecord> result = _records
                .Where(record => record.ActorId == actorId)
                .OrderBy(record => record.OccurredAtUtc)
                .ThenBy(record => record.Id)
                .ToArray();

            return Task.FromResult(result);
        }
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            IReadOnlyList<ImpersonationAuditRecord> result = _records
                .OrderBy(record => record.OccurredAtUtc)
                .ThenBy(record => record.Id)
                .ToArray();

            return Task.FromResult(result);
        }
    }
}
