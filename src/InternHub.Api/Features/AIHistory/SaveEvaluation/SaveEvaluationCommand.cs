using System.Security.Claims;

namespace InternHub.Api.Features.AIHistory.SaveEvaluation;

public sealed record SaveEvaluationCommand(
    ClaimsPrincipal? User,
    Guid OfferId,
    string RawCvContent,
    string Provider,
    string PromptVersion,
    IReadOnlyList<string> MatchedSkills,
    IReadOnlyList<string> MissingSkills,
    string ConsentVersion,
    bool HasOptedIn = false);
