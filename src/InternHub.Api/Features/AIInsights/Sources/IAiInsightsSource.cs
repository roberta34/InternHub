namespace InternHub.Api.Features.AIInsights.Sources;

// sursa da doar numaratori; identificatorii raman inauntrul ei
public interface IAiInsightsSource
{
    Task<AiAggregateSnapshot> LoadAggregatesAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken);
}
