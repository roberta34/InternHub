using System.Security.Claims;
using InternHub.Api.Domain.AIHistory;

namespace InternHub.Tests.Unit.AIHistory;

internal sealed class FakeAiEvaluationHistoryRepository : IAiEvaluationHistoryRepository
{
    private readonly List<AiEvaluationHistory> _histories = [];

    public int AddCalls { get; private set; }
    public int GetByStudentCalls { get; private set; }
    public int DeleteByStudentCalls { get; private set; }
    public Guid? LastStudentId { get; private set; }
    public Guid? LastDeletedStudentId { get; private set; }
    public AiEvaluationHistory? AddedHistory { get; private set; }
    public bool AddResult { get; set; } = true;

    public Task<bool> AddAsync(
        AiEvaluationHistory history,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AddCalls++;
        AddedHistory = history;

        if (AddResult)
        {
            _histories.Add(history);
        }

        return Task.FromResult(AddResult);
    }

    public Task<IReadOnlyList<AiEvaluationHistory>> GetByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GetByStudentCalls++;
        LastStudentId = studentId;

        IReadOnlyList<AiEvaluationHistory> result = _histories
            .Where(history => history.StudentId == studentId)
            .ToArray();

        return Task.FromResult(result);
    }

    public Task<int> DeleteByStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DeleteByStudentCalls++;
        LastDeletedStudentId = studentId;
        var removed = _histories.RemoveAll(history => history.StudentId == studentId);
        return Task.FromResult(removed);
    }

    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(0);
    }
}

internal static class AiEvaluationHistoryTestSupport
{
    public static ClaimsPrincipal CreateStudentPrincipal(Guid studentId) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, "Student"),
                new Claim("student_id", studentId.ToString("D"))
            ],
            authenticationType: "UnitTest"));

    public static ClaimsPrincipal CreateRecruiterPrincipal() =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, "Recruiter"),
                new Claim("recruiter_id", Guid.NewGuid().ToString("D"))
            ],
            authenticationType: "UnitTest"));

    public static AiEvaluationHistory CreateHistory(Guid studentId)
    {
        var result = AiEvaluationHistory.Create(
            studentId,
            Guid.NewGuid(),
            "TestProvider",
            "prompt-v1",
            new string('a', 64),
            1,
            ["csharp"],
            ["sql"],
            new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2027, 2, 15, 0, 0, 0, DateTimeKind.Utc),
            "consent-v1");

        return result.Value!;
    }
}
