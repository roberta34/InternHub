using System.Security.Claims;

namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public sealed record GetSkillGapInsightsQuery(
    ClaimsPrincipal? User,
    string? FromDate,
    string? ToDate);
