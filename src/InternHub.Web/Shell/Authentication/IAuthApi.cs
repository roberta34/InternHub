using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public interface IAuthApi
{
    Task<ApiResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiResult<CurrentUserResponse>> GetCurrentUserAsync(
        CancellationToken cancellationToken = default);
}
