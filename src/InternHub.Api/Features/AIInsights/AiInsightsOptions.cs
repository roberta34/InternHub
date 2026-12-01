using InternHub.Api.Features.AIInsights.Calculation;

namespace InternHub.Api.Features.AIInsights;

public sealed class AiInsightsOptions
{
    public const string SectionName = "AIInsights";
    public const int LowestAllowedCohortSize = 5;
    public const int HighestAllowedCohortSize = 1000;
    public const double HighestAllowedSmoothingAlpha = 10;
    public const int HighestAllowedPeriodDays = 366;
    public const int HighestAllowedSkillCount = 200;

    public int MinimumCohortSize { get; set; } = 10;

    public double SmoothingAlpha { get; set; } = 1.0;

    public int DefaultPeriodDays { get; set; } = 30;

    public int MaximumPeriodDays { get; set; } = HighestAllowedPeriodDays;

    public double TrendTolerance { get; set; } = 0.05;

    public int MaximumSkills { get; set; } = 50;

    // comparatiile de forma "x >= a && x <= b" pica si pentru NaN, deci nu trece nimic ciudat
    public bool IsValid() =>
        MinimumCohortSize >= LowestAllowedCohortSize
        && MinimumCohortSize <= HighestAllowedCohortSize
        && SmoothingAlpha >= 0
        && SmoothingAlpha <= HighestAllowedSmoothingAlpha
        && MaximumPeriodDays >= 1
        && MaximumPeriodDays <= HighestAllowedPeriodDays
        && DefaultPeriodDays >= 1
        && DefaultPeriodDays <= MaximumPeriodDays
        && TrendTolerance >= 0
        && TrendTolerance <= 1
        && MaximumSkills >= 1
        && MaximumSkills <= HighestAllowedSkillCount;

    public SkillGapInsightsSettings ToSettings() =>
        new(MinimumCohortSize, SmoothingAlpha, TrendTolerance, MaximumSkills);
}
