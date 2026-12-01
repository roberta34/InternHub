using System.Security.Claims;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Infrastructure.AI.History;

public interface IAiEvaluationHistorySaveAdapter
{
    Task<Result<AiEvaluationHistorySaveOutcome>> SaveAsync(
        ClaimsPrincipal? user,
        bool hasOptedIn,
        Guid offerId,
        string rawCvContent,
        RecruiterEvaluationResult evaluation,
        CancellationToken cancellationToken = default);
}
