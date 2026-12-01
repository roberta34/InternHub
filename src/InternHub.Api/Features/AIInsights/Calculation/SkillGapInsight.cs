namespace InternHub.Api.Features.AIInsights.Calculation;

public sealed record SkillGapInsight(
    string Skill,
    int MissingCount,
    int DistinctContributors,
    double Frequency,
    double SmoothedRate,
    double? PreviousSmoothedRate,
    double? RateChange,
    SkillGapTrend Trend);
