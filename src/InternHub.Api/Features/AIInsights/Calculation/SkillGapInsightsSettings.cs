namespace InternHub.Api.Features.AIInsights.Calculation;

public sealed record SkillGapInsightsSettings(
    int MinimumCohortSize,
    double SmoothingAlpha,
    double TrendTolerance,
    int MaximumSkills);
