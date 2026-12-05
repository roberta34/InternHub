using InternHub.Api.Infrastructure.AI.History;

namespace InternHub.Api.Infrastructure.AI.Fallback;

public sealed class AiExecutionTrace
{
    public string Provider { get; set; } = string.Empty;
    public bool FallbackUsed { get; set; }
    internal AiEvaluationHistorySaveOutcome HistoryOutcome { get; set; } =
        AiEvaluationHistorySaveOutcome.NotRequested;

    public void Reset()
    {
        Provider = string.Empty;
        FallbackUsed = false;
        HistoryOutcome = AiEvaluationHistorySaveOutcome.NotRequested;
    }
}
