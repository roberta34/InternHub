using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Features.StudentCvFeedback;
using InternHub.Api.Infrastructure.AI.Baseline;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.AI.Ollama;

namespace InternHub.Api.Infrastructure.AI.Fallback;

public sealed class OllamaFallbackDecorator(
    IRecruiterEvaluationService primary,
    IRecruiterEvaluationService fallback,
    AiExecutionTrace trace,
    IAiEvaluationVersionContext versionContext) : IRecruiterEvaluationService
{
    public async Task<RecruiterEvaluationResult> AnalyzeAsync(
        string cvContent,
        string offerRequirements,
        CancellationToken cancellationToken = default)
    {
        trace.Reset();
        versionContext.BeginEvaluation();

        try
        {
            var result = await primary.AnalyzeAsync(
                cvContent,
                offerRequirements,
                cancellationToken);

            versionContext.Record("Ollama", OllamaRecruiterEvaluationService.PromptVersion);
            trace.Provider = "Ollama";
            return result;
        }
        catch (StudentCvFeedbackProviderException exception)
            when (!cancellationToken.IsCancellationRequested &&
                  exception.Kind is StudentCvFeedbackFailureKind.ProviderUnavailable
                      or StudentCvFeedbackFailureKind.Timeout
                      or StudentCvFeedbackFailureKind.InvalidEvaluation)
        {
            return await AnalyzeWithFallbackAsync(cvContent, offerRequirements, cancellationToken);
        }
        catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested)
        {
            return await AnalyzeWithFallbackAsync(cvContent, offerRequirements, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return await AnalyzeWithFallbackAsync(cvContent, offerRequirements, cancellationToken);
        }
        catch (InvalidOperationException) when (!cancellationToken.IsCancellationRequested)
        {
            return await AnalyzeWithFallbackAsync(cvContent, offerRequirements, cancellationToken);
        }
    }

    private async Task<RecruiterEvaluationResult> AnalyzeWithFallbackAsync(
        string cvContent,
        string offerRequirements,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await fallback.AnalyzeAsync(cvContent, offerRequirements, cancellationToken);

        versionContext.Record("Baseline", KeywordRecruiterEvaluationService.RulesVersion);
        trace.Provider = "Baseline";
        trace.FallbackUsed = true;
        return result;
    }
}
