using System.Security.Claims;

namespace InternHub.Api.Features.AIHistory.GetMyHistory;

public sealed record GetMyHistoryQuery(ClaimsPrincipal? User);
