using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.SaveEvaluation;

public interface ISaveEvaluationHandler
{
    Task<Result<SaveEvaluationResponse>> HandleAsync(
        SaveEvaluationCommand command,
        CancellationToken cancellationToken = default);
}
