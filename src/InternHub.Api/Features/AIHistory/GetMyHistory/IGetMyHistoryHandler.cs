using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.GetMyHistory;

public interface IGetMyHistoryHandler
{
    Task<Result<IReadOnlyList<GetMyHistoryResponse>>> HandleAsync(
        GetMyHistoryQuery query,
        CancellationToken cancellationToken = default);
}
