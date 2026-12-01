using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public interface IStartImpersonationHandler
{
    Task<Result<StartImpersonationResponse>> HandleAsync(
        StartImpersonationCommand command,
        CancellationToken cancellationToken = default);
}
