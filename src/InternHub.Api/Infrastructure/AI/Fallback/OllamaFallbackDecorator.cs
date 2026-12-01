using InternHub.Api.Features.RecruiterEvaluation;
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
        catch (Exception exception) when (IsEligible(exception, cancellationToken))
        {
            var result = await fallback.AnalyzeAsync(
                cvContent,
                offerRequirements,
                cancellationToken);

            versionContext.Record("Baseline", KeywordRecruiterEvaluationService.RulesVersion);
            trace.Provider = "Baseline";
            trace.FallbackUsed = true;
            return result;
        }
    }

    private static bool IsEligible(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && exception is HttpRequestException
            or OperationCanceledException
            or InvalidOperationException;
}
