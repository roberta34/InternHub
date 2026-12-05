using InternHub.Api.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Shared.Fakes;

/// <summary>
/// Counts SaveChangesAsync calls. When <see cref="ThrowConcurrencyConflict"/> is set, the call is
/// still counted and then fails with <see cref="DbUpdateConcurrencyException"/>, like EF does when
/// a concurrency token no longer matches.
/// </summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveChangesCallCount { get; private set; }

    public bool ThrowConcurrencyConflict { get; set; }

    public int AffectedRows { get; set; } = 1;

    public CancellationToken LastCancellationToken { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveChangesCallCount++;
        LastCancellationToken = cancellationToken;

        if (ThrowConcurrencyConflict)
        {
            throw new DbUpdateConcurrencyException("Simulated concurrency conflict.");
        }

        return Task.FromResult(AffectedRows);
    }
}
