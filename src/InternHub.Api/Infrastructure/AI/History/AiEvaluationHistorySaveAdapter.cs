using System.Security.Claims;
using InternHub.Api.Features.AIHistory.SaveEvaluation;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.AI.Fallback;
using Microsoft.Extensions.Configuration;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationHistorySaveAdapter(
    ISaveEvaluationHandler saveEvaluationHandler,
    IStudentAccessGuard studentAccessGuard,
    AiExecutionTrace executionTrace,
    IAiEvaluationVersionContext evaluationVersionContext,
    IAiEvaluationVersionResolver evaluationVersionResolver,
    IConfiguration configuration) : IAiEvaluationHistorySaveAdapter
{
    private const string ConsentVersionConfigurationKey =
        "AIHistory:Evaluation:ConsentVersion";

    public async Task<Result<AiEvaluationHistorySaveOutcome>> SaveAsync(
        ClaimsPrincipal? user,
        bool hasOptedIn,
        Guid offerId,
        string rawCvContent,
        RecruiterEvaluationResult evaluation,
        CancellationToken cancellationToken = default)
    {
        if (!hasOptedIn)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Success(
                AiEvaluationHistorySaveOutcome.NotRequested);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var access = await studentAccessGuard.ResolveAuthenticatedStudentAsync(
            user,
            cancellationToken);

        if (access.Status == StudentAccessStatus.Unauthorized)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Unauthorized(
                access.Error ?? "Authentication is required.");
        }

        if (access.Status == StudentAccessStatus.Forbidden ||
            access.StudentId is null)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Forbidden(
                access.Error ?? "An authenticated student identity is required.");
        }

        if (evaluation is null)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Validation(
                "The completed AI evaluation is required.");
        }

        var consentVersion = configuration[ConsentVersionConfigurationKey];

        if (!evaluationVersionResolver.TryResolve(
                executionTrace,
                evaluationVersionContext.Current,
                out var promptVersion) ||
            string.IsNullOrWhiteSpace(consentVersion))
        {
            return Result<AiEvaluationHistorySaveOutcome>.Success(
                AiEvaluationHistorySaveOutcome.Unavailable);
        }

        var saveResult = await saveEvaluationHandler.HandleAsync(
            new SaveEvaluationCommand(
                user,
                offerId,
                rawCvContent,
                executionTrace.Provider,
                promptVersion,
                evaluation.MatchedSkills,
                evaluation.MissingSkills,
                consentVersion,
                HasOptedIn: true),
            cancellationToken);

        if (saveResult.Status == ResultStatus.Unauthorized)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Unauthorized(
                saveResult.Error ?? "Authentication is required.");
        }

        if (saveResult.Status == ResultStatus.Forbidden)
        {
            return Result<AiEvaluationHistorySaveOutcome>.Forbidden(
                saveResult.Error ?? "An authenticated student identity is required.");
        }

        if (saveResult.Status == ResultStatus.Success &&
            saveResult.Value is { Saved: true })
        {
            return Result<AiEvaluationHistorySaveOutcome>.Success(
                AiEvaluationHistorySaveOutcome.Saved);
        }

        if (saveResult.Status == ResultStatus.Success &&
            saveResult.Value is { Saved: false })
        {
            return Result<AiEvaluationHistorySaveOutcome>.Success(
                AiEvaluationHistorySaveOutcome.Unavailable);
        }

        return saveResult.Status switch
        {
            ResultStatus.ServiceUnavailable =>
                Result<AiEvaluationHistorySaveOutcome>.Success(
                    AiEvaluationHistorySaveOutcome.Unavailable),
            ResultStatus.Validation =>
                Result<AiEvaluationHistorySaveOutcome>.Validation(
                    "AI evaluation history could not be saved."),
            ResultStatus.NotFound =>
                Result<AiEvaluationHistorySaveOutcome>.NotFound(
                    "AI evaluation history could not be saved."),
            ResultStatus.Conflict =>
                Result<AiEvaluationHistorySaveOutcome>.Conflict(
                    "AI evaluation history could not be saved."),
            _ =>
                Result<AiEvaluationHistorySaveOutcome>.Success(
                    AiEvaluationHistorySaveOutcome.Unavailable)
        };
    }
}
