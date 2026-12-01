using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

namespace InternHub.Api.Features.SupportImpersonation.StopImpersonation;

public interface IStopImpersonationHandler
{
    Task<Result<ImpersonationSessionStatusResponse>> HandleStopAsync(
        StopImpersonationCommand command,
        CancellationToken cancellationToken = default);

    Task<Result<ImpersonationSessionStatusResponse>> HandleRevokeAsync(
        RevokeImpersonationCommand command,
        CancellationToken cancellationToken = default);
}
