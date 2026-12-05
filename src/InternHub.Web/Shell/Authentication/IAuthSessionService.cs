using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public interface IAuthSessionService
{
    Task<ApiResult<CurrentUserState>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiResult<CurrentUserState>> RestoreAsync(
        CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);
}
