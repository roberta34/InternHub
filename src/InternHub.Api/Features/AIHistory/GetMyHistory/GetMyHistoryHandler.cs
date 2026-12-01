using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.GetMyHistory;

public sealed class GetMyHistoryHandler(
    IAiEvaluationHistoryRepository historyRepository,
    IStudentAccessGuard studentAccessGuard) : IGetMyHistoryHandler
{
    public async Task<Result<IReadOnlyList<GetMyHistoryResponse>>> HandleAsync(
        GetMyHistoryQuery query,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = await studentAccessGuard.ResolveAuthenticatedStudentAsync(
            query.User,
            cancellationToken);

        if (access.Status == StudentAccessStatus.Unauthorized)
        {
            return Result<IReadOnlyList<GetMyHistoryResponse>>.Unauthorized(
                access.Error ?? "Authentication is required.");
        }

        if (access.Status == StudentAccessStatus.Forbidden ||
            access.StudentId is null)
        {
            return Result<IReadOnlyList<GetMyHistoryResponse>>.Forbidden(
                access.Error ?? "An authenticated student identity is required.");
        }

        var history = await historyRepository.GetByStudentAsync(
            access.StudentId.Value,
            cancellationToken);

        var response = history
            .Select(item => new GetMyHistoryResponse(
                item.Id,
                item.OfferId,
                item.Provider,
                item.PromptVersion,
                item.MatchedSkillsNormalized,
                item.MissingSkillsNormalized,
                item.EvaluatedAtUtc,
                item.ExpiresAtUtc))
            .ToArray();

        return Result<IReadOnlyList<GetMyHistoryResponse>>.Success(response);
    }
}
