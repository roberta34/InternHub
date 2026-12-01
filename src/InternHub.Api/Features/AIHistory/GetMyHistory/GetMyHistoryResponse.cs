namespace InternHub.Api.Features.AIHistory.GetMyHistory;

public sealed record GetMyHistoryResponse(
    Guid Id,
    Guid OfferId,
    string Provider,
    string PromptVersion,
    IReadOnlyList<string> MatchedSkills,
    IReadOnlyList<string> MissingSkills,
    DateTime EvaluatedAtUtc,
    DateTime ExpiresAtUtc);
