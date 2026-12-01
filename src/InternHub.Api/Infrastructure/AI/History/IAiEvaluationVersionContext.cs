namespace InternHub.Api.Infrastructure.AI.History;

public interface IAiEvaluationVersionContext
{
    AiEvaluationVersionMetadata? Current { get; }

    void BeginEvaluation();

    void Record(string provider, string version);
}
