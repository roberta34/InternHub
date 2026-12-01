namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationVersionContext : IAiEvaluationVersionContext
{
    public AiEvaluationVersionMetadata? Current { get; private set; }

    public void BeginEvaluation()
    {
        Current = null;
    }

    public void Record(string provider, string version)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            throw new ArgumentException("Provider is required.", nameof(provider));
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new ArgumentException("Evaluation version is required.", nameof(version));
        }

        Current = new AiEvaluationVersionMetadata(provider.Trim(), version.Trim());
    }
}
