using InternHub.Api.Infrastructure.Persistence;

namespace InternHub.Tests.Shared.Fakes;

internal sealed class FakeSupportSessionLookup : ISupportSessionLookup
{
    public HashSet<Guid> StudentsWithActiveSession { get; } = [];

    public int CallCount { get; private set; }

    public Task<bool> HasActiveSessionForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        return Task.FromResult(StudentsWithActiveSession.Contains(studentId));
    }
}
