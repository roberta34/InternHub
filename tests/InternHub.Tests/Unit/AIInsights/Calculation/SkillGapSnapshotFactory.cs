using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.Sources;

namespace InternHub.Tests.Unit.AIInsights.Calculation;

internal static class SkillGapSnapshotFactory
{
    public static SkillGapInsightsSettings DefaultSettings { get; } = new(
        MinimumCohortSize: 10,
        SmoothingAlpha: 1.0,
        TrendTolerance: 0.05,
        MaximumSkills: 50);

    public static AiAggregateSnapshot Snapshot(
        int eligibleEvaluations,
        int distinctContributors,
        params AiSkillAggregateRow[] skills) =>
        new(eligibleEvaluations, distinctContributors, skills);

    public static AiSkillAggregateRow Row(
        string skill,
        int missingCount,
        int distinctContributors) =>
        new(skill, missingCount, distinctContributors);
}
