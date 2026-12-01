using System.Security.Claims;

namespace InternHub.Api.Features.AIHistory.DeleteMyHistory;

public sealed record DeleteMyHistoryCommand(ClaimsPrincipal? User);
