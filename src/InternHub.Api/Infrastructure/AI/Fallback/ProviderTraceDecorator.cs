using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Infrastructure.AI.Baseline;
using InternHub.Api.Infrastructure.AI.Ollama;
using InternHub.Api.Infrastructure.AI.History;

namespace InternHub.Api.Infrastructure.AI.Fallback;

public sealed class ProviderTraceDecorator(
    IRecruiterEvaluationService inner,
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
        var (provider, version) = GetProviderMetadata(inner);
        var result = await inner.AnalyzeAsync(cvContent, offerRequirements, cancellationToken);

        versionContext.Record(provider, version);
        trace.Provider = provider;
        return result;
    }

    private static (string Provider, string Version) GetProviderMetadata(
        IRecruiterEvaluationService service) =>
        service switch
        {
            KeywordRecruiterEvaluationService =>
                ("Baseline", KeywordRecruiterEvaluationService.RulesVersion),
            OllamaRecruiterEvaluationService =>
                ("Ollama", OllamaRecruiterEvaluationService.PromptVersion),
            _ => throw new InvalidOperationException(
                "The recruiter evaluation provider is not supported.")
        };
}
