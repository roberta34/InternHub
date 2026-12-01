using InternHub.Api.Features.AIInsights.Sources;

namespace InternHub.Api.Infrastructure.AI.Insights;

// sursa de rezerva: fara date reale nu inventam nimic, deci API-ul raspunde InsufficientData
public sealed class EmptyAiInsightsSource : IAiInsightsSource
{
    private static readonly AiAggregateSnapshot EmptySnapshot =
        new(0, 0, Array.Empty<AiSkillAggregateRow>());

    public Task<AiAggregateSnapshot> LoadAggregatesAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(EmptySnapshot);
    }
}
