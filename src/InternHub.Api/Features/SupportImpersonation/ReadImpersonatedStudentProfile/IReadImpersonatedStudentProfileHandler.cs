using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;

public interface IReadImpersonatedStudentProfileHandler
{
    Task<Result<ImpersonatedStudentProfileResponse>> HandleAsync(
        ReadImpersonatedStudentProfileQuery query,
        CancellationToken cancellationToken = default);
}
