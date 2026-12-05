using System.Data.Common;
using System.Security.Claims;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.StudentCvFeedback;
using InternHub.Api.Infrastructure.AI.Fallback;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Features.Offers.CvFeedback;

public sealed class CvFeedbackHandler(
    IOfferRepository offers,
    IRecruiterEvaluationService evaluator,
    IStudentAccessGuard studentAccessGuard,
    IAiEvaluationHistorySaveAdapter historySaveAdapter,
    ILogger<CvFeedbackHandler> logger,
    AiExecutionTrace? executionTrace = null) : ICvFeedbackHandler
{
    public const int MaximumCvLength = 20_000;

    private readonly AiExecutionTrace _executionTrace = executionTrace ?? new();

    public async Task<Result<CvFeedbackResponse>> HandleAsync(
        CvFeedbackCommand command,
        ClaimsPrincipal? user,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _executionTrace.HistoryOutcome = AiEvaluationHistorySaveOutcome.NotRequested;

        if (string.IsNullOrWhiteSpace(command.CvText))
        {
            return Result<CvFeedbackResponse>.Validation(
                "CV text must not be empty.");
        }

        if (command.CvText.Length > MaximumCvLength)
        {
            return Result<CvFeedbackResponse>.Validation(
                $"CV text must not exceed {MaximumCvLength} characters.");
        }

        var offer = offers.GetById(command.OfferId);
        if (offer is null)
        {
            return Result<CvFeedbackResponse>.NotFound(
                $"Offer {command.OfferId} not found.");
        }

        if (command.SaveToHistory)
        {
            var access = await studentAccessGuard.ResolveAuthenticatedStudentAsync(
                user,
                cancellationToken);

            if (access.Status == StudentAccessStatus.Unauthorized)
            {
                return Result<CvFeedbackResponse>.Unauthorized(
                    access.Error ?? "Authentication is required.");
            }

            if (access.Status == StudentAccessStatus.Forbidden ||
                access.StudentId is null)
            {
                return Result<CvFeedbackResponse>.Forbidden(
                    access.Error ?? "An authenticated student identity is required.");
            }
        }

        RecruiterEvaluationResult evaluation;
        try
        {
            evaluation = await evaluator.AnalyzeAsync(
                command.CvText,
                offer.Requirements,
                cancellationToken);
        }
        catch (StudentCvFeedbackProviderException exception)
            when (exception.Kind is
                StudentCvFeedbackFailureKind.ProviderUnavailable
                or StudentCvFeedbackFailureKind.Timeout
                or StudentCvFeedbackFailureKind.InvalidEvaluation)
        {
            return ProviderUnavailable();
        }

        if (command.SaveToHistory)
        {
            var saveResult = await SaveHistoryAsync(
                user, command.OfferId, command.CvText, evaluation, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (saveResult.Status == ResultStatus.Unauthorized)
            {
                return Result<CvFeedbackResponse>.Unauthorized(
                    saveResult.Error ?? "Authentication is required.");
            }

            if (saveResult.Status == ResultStatus.Forbidden)
            {
                return Result<CvFeedbackResponse>.Forbidden(
                    saveResult.Error ?? "An authenticated student identity is required.");
            }

            if (saveResult.Status == ResultStatus.Success &&
                saveResult.Value == AiEvaluationHistorySaveOutcome.Saved)
            {
                _executionTrace.HistoryOutcome = AiEvaluationHistorySaveOutcome.Saved;
            }
            else
            {
                _executionTrace.HistoryOutcome = AiEvaluationHistorySaveOutcome.Unavailable;
                logger.LogWarning(
                    "AI evaluation history save was unsuccessful or unavailable; returning CV feedback without history.");
            }
        }

        return Result<CvFeedbackResponse>.Success(
            new CvFeedbackResponse(
                evaluation.MatchedSkills,
                evaluation.MissingSkills,
                evaluation.Suggestions,
                evaluation.Summary));
    }

    private async Task<Result<AiEvaluationHistorySaveOutcome>> SaveHistoryAsync(
        ClaimsPrincipal? user,
        Guid offerId,
        string cvText,
        RecruiterEvaluationResult evaluation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await historySaveAdapter.SaveAsync(
                user, hasOptedIn: true, offerId, cvText, evaluation, cancellationToken);
        }
        catch (DbUpdateException)
        {
            return HistoryUnavailable();
        }
        catch (DbException)
        {
            return HistoryUnavailable();
        }
        catch (InvalidOperationException)
        {
            return HistoryUnavailable();
        }
    }

    private static Result<AiEvaluationHistorySaveOutcome> HistoryUnavailable() =>
        Result<AiEvaluationHistorySaveOutcome>.Success(AiEvaluationHistorySaveOutcome.Unavailable);

    private static Result<CvFeedbackResponse> ProviderUnavailable() =>
        Result<CvFeedbackResponse>.ServiceUnavailable(
            "CV feedback is temporarily unavailable.");
}
