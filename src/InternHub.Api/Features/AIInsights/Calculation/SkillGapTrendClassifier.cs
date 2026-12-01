namespace InternHub.Api.Features.AIInsights.Calculation;

public static class SkillGapTrendClassifier
{
    private sealed record TrendRule(Func<double, double, bool> Matches, SkillGapTrend Trend);

    // regulile se verifica in ordine; daca nu se potriveste nimic, e stabil
    private static readonly IReadOnlyList<TrendRule> Rules =
    [
        new((rateChange, tolerance) => rateChange > 0 && rateChange >= tolerance, SkillGapTrend.Rising),
        new((rateChange, tolerance) => rateChange < 0 && rateChange <= -tolerance, SkillGapTrend.Falling)
    ];

    public static SkillGapTrend Classify(double? rateChange, double tolerance)
    {
        if (rateChange is null)
        {
            return SkillGapTrend.NotComparable;
        }

        return Rules
            .Where(rule => rule.Matches(rateChange.Value, tolerance))
            .Select(rule => rule.Trend)
            .DefaultIfEmpty(SkillGapTrend.Stable)
            .First();
    }
}
