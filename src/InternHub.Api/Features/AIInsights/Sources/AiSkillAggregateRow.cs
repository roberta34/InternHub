namespace InternHub.Api.Features.AIInsights.Sources;

public sealed record AiSkillAggregateRow(
    string Skill,
    int MissingCount,
    int DistinctContributors);
