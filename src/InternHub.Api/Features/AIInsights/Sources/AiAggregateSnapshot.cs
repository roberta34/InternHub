namespace InternHub.Api.Features.AIInsights.Sources;

public sealed record AiAggregateSnapshot(
    int EligibleEvaluations,
    int DistinctContributors,
    IReadOnlyList<AiSkillAggregateRow> Skills);
