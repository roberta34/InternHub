using InternHub.Api.Infrastructure.AI.Fallback;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationVersionResolver : IAiEvaluationVersionResolver
{
    public bool TryResolve(
        AiExecutionTrace executionTrace,
        AiEvaluationVersionMetadata? metadata,
        out string version)
    {
        version = string.Empty;

        if (string.IsNullOrWhiteSpace(executionTrace.Provider) ||
            metadata is null ||
            string.IsNullOrWhiteSpace(metadata.Provider) ||
            string.IsNullOrWhiteSpace(metadata.Version) ||
            !IsSupportedProvider(executionTrace.Provider) ||
            (executionTrace.FallbackUsed &&
             !string.Equals(
                 executionTrace.Provider.Trim(),
                 "Baseline",
                 StringComparison.OrdinalIgnoreCase)) ||
            !string.Equals(
                executionTrace.Provider.Trim(),
                metadata.Provider.Trim(),
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        version = metadata.Version.Trim();
        return true;
    }

    private static bool IsSupportedProvider(string provider) =>
        string.Equals(provider.Trim(), "Baseline", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(provider.Trim(), "Ollama", StringComparison.OrdinalIgnoreCase);
}
