using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public interface IGetSkillGapInsightsHandler
{
    Task<Result<GetSkillGapInsightsResponse>> HandleAsync(
        GetSkillGapInsightsQuery query,
        CancellationToken cancellationToken = default);
}
