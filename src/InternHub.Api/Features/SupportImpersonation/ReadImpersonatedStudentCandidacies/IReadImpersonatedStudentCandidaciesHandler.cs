using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;

public interface IReadImpersonatedStudentCandidaciesHandler
{
    Task<Result<ImpersonatedStudentCandidaciesResponse>> HandleAsync(
        ReadImpersonatedStudentCandidaciesQuery query,
        CancellationToken cancellationToken = default);
}
