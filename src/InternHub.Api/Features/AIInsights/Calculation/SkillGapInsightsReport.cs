namespace InternHub.Api.Features.AIInsights.Calculation;

public sealed record SkillGapInsightsReport(
    InsightsAvailability Availability,
    InsightsAvailability? PreviousPeriodAvailability,
    int? EligibleEvaluations,
    int? DistinctContributors,
    int SuppressedSkillCount,
    IReadOnlyList<SkillGapInsight> Skills)
{
    public static SkillGapInsightsReport InsufficientData() =>
        new(
            InsightsAvailability.InsufficientData,
            null,
            null,
            null,
            0,
            Array.Empty<SkillGapInsight>());
}
