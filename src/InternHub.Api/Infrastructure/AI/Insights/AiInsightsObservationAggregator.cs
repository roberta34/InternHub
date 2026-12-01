using InternHub.Api.Features.AIInsights.Sources;

namespace InternHub.Api.Infrastructure.AI.Insights;

public sealed class AiInsightsObservationAggregator
{
    public AiAggregateSnapshot Aggregate(
        IEnumerable<AiInsightsObservation> observations,
        DateTime fromUtc,
        DateTime toUtc,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(observations);

        // aceeasi pereche student + oferta conteaza o singura data: ramane ultima evaluare
        var eligibleEvaluations = observations
            .Where(observation => observation is not null)
            .Where(observation =>
                observation.EvaluatedAtUtc >= fromUtc &&
                observation.EvaluatedAtUtc < toUtc &&
                observation.ExpiresAtUtc > nowUtc)
            .GroupBy(observation => (observation.StudentId, observation.OfferId))
            .Select(group => group
                .OrderByDescending(observation => observation.EvaluatedAtUtc)
                .ThenByDescending(observation => observation.EvaluationId)
                .First())
            .Select(observation => new EligibleEvaluation(
                observation.StudentId,
                NormalizedDistinctSkills(observation.MissingSkills)))
            .ToArray();

        var skillRows = eligibleEvaluations
            .SelectMany(evaluation => evaluation.MissingSkills
                .Select(skill => (Skill: skill, evaluation.StudentId)))
            .GroupBy(mention => mention.Skill, StringComparer.Ordinal)
            .Select(group => new AiSkillAggregateRow(
                group.Key,
                group.Count(),
                group.Select(mention => mention.StudentId).Distinct().Count()))
            .OrderBy(row => row.Skill, StringComparer.Ordinal)
            .ToArray();

        return new AiAggregateSnapshot(
            eligibleEvaluations.Length,
            eligibleEvaluations.Select(evaluation => evaluation.StudentId).Distinct().Count(),
            skillRows);
    }

    private static IReadOnlyList<string> NormalizedDistinctSkills(IReadOnlyList<string>? missingSkills) =>
        (missingSkills ?? Array.Empty<string>())
            .Select(skill => SkillNameNormalizer.TryNormalize(skill, out var normalizedSkill)
                ? normalizedSkill
                : null)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    private sealed record EligibleEvaluation(Guid StudentId, IReadOnlyList<string> MissingSkills);
}
