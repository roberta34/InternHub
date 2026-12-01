namespace InternHub.Api.Infrastructure.AI.Insights;

// o evaluare citita din istoric; traieste doar intre query si agregator, nu iese din adaptor
public sealed record AiInsightsObservation(
    Guid EvaluationId,
    Guid StudentId,
    Guid OfferId,
    DateTime EvaluatedAtUtc,
    DateTime ExpiresAtUtc,
    IReadOnlyList<string> MissingSkills);
