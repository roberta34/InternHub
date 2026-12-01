using InternHub.Api.Infrastructure.AI.Fallback;

namespace InternHub.Api.Infrastructure.AI.History;

public interface IAiEvaluationVersionResolver
{
    bool TryResolve(
        AiExecutionTrace executionTrace,
        AiEvaluationVersionMetadata? metadata,
        out string version);
}
