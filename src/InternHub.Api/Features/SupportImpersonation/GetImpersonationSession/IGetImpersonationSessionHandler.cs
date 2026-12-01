using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

public interface IGetImpersonationSessionHandler
{
    Task<Result<ImpersonationSessionStatusResponse>> HandleCurrentAsync(
        GetCurrentImpersonationSessionQuery query,
        CancellationToken cancellationToken = default);

    Task<Result<ImpersonationSessionStatusResponse>> HandleByIdAsync(
        GetImpersonationSessionByIdQuery query,
        CancellationToken cancellationToken = default);
}
