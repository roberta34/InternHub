namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public sealed record GetSkillGapInsightsResponse(
    string Status,
    DateTime FromUtc,
    DateTime ToUtc,
    DateTime PreviousFromUtc,
    DateTime PreviousToUtc,
    int MinimumCohortSize,
    int? EligibleEvaluations,
    int? DistinctContributors,
    string? PreviousPeriodStatus,
    int SuppressedSkillCount,
    IReadOnlyList<SkillGapInsightResponse> Skills);

public sealed record SkillGapInsightResponse(
    string Skill,
    int MissingCount,
    int DistinctContributors,
    double Frequency,
    double SmoothedRate,
    double? PreviousSmoothedRate,
    double? RateChange,
    string Trend);
