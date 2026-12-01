using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIHistory.DeleteMyHistory;

public interface IDeleteMyHistoryHandler
{
    Task<Result<bool>> HandleAsync(
        DeleteMyHistoryCommand command,
        CancellationToken cancellationToken = default);
}
