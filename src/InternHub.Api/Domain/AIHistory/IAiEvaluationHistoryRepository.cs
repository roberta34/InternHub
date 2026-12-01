namespace InternHub.Api.Domain.AIHistory;

public interface IAiEvaluationHistoryRepository
{
    Task<bool> AddAsync(
        AiEvaluationHistory history,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AiEvaluationHistory>> GetByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<int> DeleteByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<int> DeleteExpiredAsync(
        CancellationToken cancellationToken = default);
}
