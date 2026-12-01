using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Infrastructure.AI.Insights;

namespace InternHub.Tests.Unit.AIInsights.Evaluation;

/// <summary>
/// Acelasi drum ca in productie, dar fara baza de date: agregatorul adaptorului urmat de calculator,
/// cu perioada anterioara citita doar cand cea curenta are cohorta suficienta.
/// </summary>
internal static class OfflineSkillGapPipeline
{
    private static readonly AiInsightsObservationAggregator Aggregator = new();
    private static readonly SkillGapInsightsCalculator Calculator = new();

    public static SkillGapInsightsReport Run(
        IEnumerable<AiInsightsObservation> observations,
        ReportingPeriod period,
        DateTime nowUtc,
        SkillGapInsightsSettings settings)
    {
        var materialized = observations.ToArray();
        var current = Aggregate(materialized, period, nowUtc);
        var previous = Calculator.HasSufficientCohort(current, settings)
            ? Aggregate(materialized, period.Previous(), nowUtc)
            : null;

        return Calculator.Calculate(current, previous, settings);
    }

    public static AiAggregateSnapshot Aggregate(
        IEnumerable<AiInsightsObservation> observations,
        ReportingPeriod period,
        DateTime nowUtc) =>
        Aggregator.Aggregate(observations, period.FromUtc, period.ToUtc, nowUtc);
}
