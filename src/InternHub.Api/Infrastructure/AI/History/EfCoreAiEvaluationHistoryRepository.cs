using InternHub.Api.Domain.AIHistory;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class EfCoreAiEvaluationHistoryRepository(
    DbContext db,
    TimeProvider timeProvider) : IAiEvaluationHistoryRepository
{
    public async Task<bool> AddAsync(
        AiEvaluationHistory history,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(history);
        cancellationToken.ThrowIfCancellationRequested();

        db.Set<AiEvaluationHistory>().Add(history);
        try
        {
            return await db.SaveChangesAsync(cancellationToken) > 0;
        }
        catch (DbUpdateException)
        {
            db.Entry(history).State = EntityState.Detached;
            return false;
        }
        catch (SqliteException)
        {
            db.Entry(history).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<AiEvaluationHistory>> GetByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        return await db.Set<AiEvaluationHistory>()
            .AsNoTracking()
            .Where(history =>
                history.StudentId == studentId &&
                history.ExpiresAtUtc > nowUtc)
            .OrderByDescending(history => history.EvaluatedAtUtc)
            .ThenBy(history => history.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<int> DeleteByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default) =>
        db.Set<AiEvaluationHistory>()
            .Where(history => history.StudentId == studentId)
            .ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteExpiredAsync(
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        return db.Set<AiEvaluationHistory>()
            .Where(history => history.ExpiresAtUtc <= nowUtc)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
