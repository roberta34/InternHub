using System.Security.Claims;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.StudentCvFeedback;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Features.Offers.CvFeedback;

public sealed class CvFeedbackHandler(
    IOfferRepository offers,
    IRecruiterEvaluationService evaluator,
    IStudentAccessGuard studentAccessGuard,
    IAiEvaluationHistorySaveAdapter historySaveAdapter,
    ILogger<CvFeedbackHandler> logger) : ICvFeedbackHandler
{
    public const int MaximumCvLength = 20_000;

    public async Task<Result<CvFeedbackResponse>> HandleAsync(
        CvFeedbackCommand command,
        ClaimsPrincipal? user,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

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
            try
            {
                var saveResult = await historySaveAdapter.SaveAsync(
                    user,
                    hasOptedIn: true,
                    command.OfferId,
                    command.CvText,
                    evaluation,
                    cancellationToken);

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

                if (saveResult.Status != ResultStatus.Success ||
                    saveResult.Value != AiEvaluationHistorySaveOutcome.Saved)
                {
                    logger.LogWarning(
                        "AI evaluation history save was unsuccessful or unavailable; returning CV feedback without history.");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                logger.LogWarning(
                    "AI evaluation history could not be saved; returning CV feedback without history.");
            }
        }

        return Result<CvFeedbackResponse>.Success(
            new CvFeedbackResponse(
                evaluation.MatchedSkills,
                evaluation.MissingSkills,
                evaluation.Suggestions,
                evaluation.Summary));
    }

    private static Result<CvFeedbackResponse> ProviderUnavailable() =>
        Result<CvFeedbackResponse>.ServiceUnavailable(
            "CV feedback is temporarily unavailable.");
}
