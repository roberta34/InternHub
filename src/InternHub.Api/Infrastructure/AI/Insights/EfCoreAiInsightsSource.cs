using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.AI.Insights;

public sealed class EfCoreAiInsightsSource(
    InternHubDbContext db,
    TimeProvider timeProvider,
    AiInsightsObservationAggregator aggregator) : IAiInsightsSource
{
    public async Task<AiAggregateSnapshot> LoadAggregatesAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // citim doar coloanele de care e nevoie: fara fingerprint, consent, provider sau prompt
        var observations = await db.AiEvaluationHistories
            .AsNoTracking()
            .Where(history =>
                history.EvaluatedAtUtc >= fromUtc &&
                history.EvaluatedAtUtc < toUtc &&
                history.ExpiresAtUtc > nowUtc)
            .Select(history => new AiInsightsObservation(
                history.Id,
                history.StudentId,
                history.OfferId,
                history.EvaluatedAtUtc,
                history.ExpiresAtUtc,
                history.MissingSkillsNormalized))
            .ToListAsync(cancellationToken);

        return aggregator.Aggregate(observations, fromUtc, toUtc, nowUtc);
    }
}
