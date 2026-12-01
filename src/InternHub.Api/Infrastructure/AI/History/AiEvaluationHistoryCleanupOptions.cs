namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationHistoryCleanupOptions
{
    public const string SectionName = "AIHistory:Cleanup";
    public const int DefaultIntervalSeconds = 86_400;
    public const int MaximumIntervalSeconds = 4_294_967;

    public bool Enabled { get; set; }
    public int IntervalSeconds { get; set; } = DefaultIntervalSeconds;
}
