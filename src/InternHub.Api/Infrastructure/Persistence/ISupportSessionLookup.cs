namespace InternHub.Api.Infrastructure.Persistence;

public interface ISupportSessionLookup
{
    Task<bool> HasActiveSessionForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);
}
