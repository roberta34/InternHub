using InternHub.Api.Features.AIInsights.Sources;

namespace InternHub.Api.Features.AIInsights.Calculation;

public sealed class SkillGapInsightsCalculator
{
    private const int RoundingDigits = 4;

    public bool HasSufficientCohort(
        AiAggregateSnapshot snapshot,
        SkillGapInsightsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(settings);

        // un snapshot incoerent (mai multi contributori decat evaluari) nu e de incredere
        return snapshot.DistinctContributors >= settings.MinimumCohortSize
            && snapshot.EligibleEvaluations >= snapshot.DistinctContributors;
    }

    public SkillGapInsightsReport Calculate(
        AiAggregateSnapshot current,
        AiAggregateSnapshot? previous,
        SkillGapInsightsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(settings);

        if (!HasSufficientCohort(current, settings))
        {
            return SkillGapInsightsReport.InsufficientData();
        }

        var currentRows = ValidRows(current);
        var visibleRows = currentRows
            .Where(row => row.DistinctContributors >= settings.MinimumCohortSize)
            .ToArray();
        var previousAvailability = PreviousAvailability(previous, settings);
        var previousRates = PreviousVisibleRates(previous, previousAvailability, settings);

        var insights = visibleRows
            .Select(row => CreateInsight(row, current.EligibleEvaluations, previousRates, settings))
            .OrderByDescending(insight => insight.SmoothedRate)
            .ThenByDescending(insight => insight.MissingCount)
            .ThenBy(insight => insight.Skill, StringComparer.Ordinal)
            .Take(settings.MaximumSkills)
            .ToArray();

        return new SkillGapInsightsReport(
            InsightsAvailability.Available,
            previousAvailability,
            current.EligibleEvaluations,
            current.DistinctContributors,
            currentRows.Count - visibleRows.Length,
            insights);
    }

    private static SkillGapInsight CreateInsight(
        AiSkillAggregateRow row,
        int eligibleEvaluations,
        IReadOnlyDictionary<string, double> previousRates,
        SkillGapInsightsSettings settings)
    {
        var frequency = Round((double)row.MissingCount / eligibleEvaluations);
        var smoothedRate = Round(AdditiveSmoothing.Rate(
            row.MissingCount,
            eligibleEvaluations,
            settings.SmoothingAlpha));
        double? previousRate = previousRates.TryGetValue(row.Skill, out var rate)
            ? rate
            : null;
        double? rateChange = previousRate is null
            ? null
            : Round(smoothedRate - previousRate.Value);

        return new SkillGapInsight(
            row.Skill,
            row.MissingCount,
            row.DistinctContributors,
            frequency,
            smoothedRate,
            previousRate,
            rateChange,
            SkillGapTrendClassifier.Classify(rateChange, settings.TrendTolerance));
    }

    private InsightsAvailability? PreviousAvailability(
        AiAggregateSnapshot? previous,
        SkillGapInsightsSettings settings)
    {
        if (previous is null)
        {
            return null;
        }

        return HasSufficientCohort(previous, settings)
            ? InsightsAvailability.Available
            : InsightsAvailability.InsufficientData;
    }

    private static IReadOnlyDictionary<string, double> PreviousVisibleRates(
        AiAggregateSnapshot? previous,
        InsightsAvailability? previousAvailability,
        SkillGapInsightsSettings settings)
    {
        if (previous is null || previousAvailability != InsightsAvailability.Available)
        {
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }

        // skillurile sub prag in perioada trecuta nu se compara, ca sa nu scapam grupuri mici
        return ValidRows(previous)
            .Where(row => row.DistinctContributors >= settings.MinimumCohortSize)
            .ToDictionary(
                row => row.Skill,
                row => Round(AdditiveSmoothing.Rate(
                    row.MissingCount,
                    previous.EligibleEvaluations,
                    settings.SmoothingAlpha)),
                StringComparer.Ordinal);
    }

    private static IReadOnlyList<AiSkillAggregateRow> ValidRows(AiAggregateSnapshot snapshot)
    {
        var rows = snapshot.Skills ?? Array.Empty<AiSkillAggregateRow>();

        // randurile ciudate de la sursa le ignoram; un skill dublat e ignorat cu totul
        return rows
            .Where(row => row is not null)
            .Where(row => IsValidRow(row, snapshot))
            .GroupBy(row => row.Skill, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Single())
            .ToArray();
    }

    private static bool IsValidRow(AiSkillAggregateRow row, AiAggregateSnapshot snapshot) =>
        !string.IsNullOrWhiteSpace(row.Skill)
        && row.MissingCount > 0
        && row.DistinctContributors > 0
        && row.DistinctContributors <= row.MissingCount
        && row.MissingCount <= snapshot.EligibleEvaluations
        && row.DistinctContributors <= snapshot.DistinctContributors;

    private static double Round(double value) =>
        Math.Round(value, RoundingDigits, MidpointRounding.AwayFromZero);
}
