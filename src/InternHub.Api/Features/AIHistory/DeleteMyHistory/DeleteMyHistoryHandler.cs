using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.DeleteMyHistory;

public sealed class DeleteMyHistoryHandler(
    IAiEvaluationHistoryRepository historyRepository,
    IStudentAccessGuard studentAccessGuard) : IDeleteMyHistoryHandler
{
    public async Task<Result<bool>> HandleAsync(
        DeleteMyHistoryCommand command,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = await studentAccessGuard.ResolveAuthenticatedStudentAsync(
            command.User,
            cancellationToken);

        if (access.Status == StudentAccessStatus.Unauthorized)
        {
            return Result<bool>.Unauthorized(
                access.Error ?? "Authentication is required.");
        }

        if (access.Status == StudentAccessStatus.Forbidden ||
            access.StudentId is null)
        {
            return Result<bool>.Forbidden(
                access.Error ?? "An authenticated student identity is required.");
        }

        await historyRepository.DeleteByStudentAsync(
            access.StudentId.Value,
            cancellationToken);

        return Result<bool>.Success(true);
    }
}
