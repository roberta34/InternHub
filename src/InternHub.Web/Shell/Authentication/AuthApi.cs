using System.Net.Http.Json;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public sealed class AuthApi(HttpResponseReader responseReader) : IAuthApi
{
    private readonly HttpResponseReader _responseReader = responseReader;

    public async Task<ApiResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, "auth/login")
        {
            Content = JsonContent.Create(request)
        };
        return await _responseReader.SendAsync<LoginResponse>(message, cancellationToken);
    }

    public async Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, "auth/register-student")
        {
            Content = JsonContent.Create(request)
        };
        return await _responseReader.SendCreatedAsync<RegisterStudentResponse>(
            message,
            cancellationToken);
    }

    public async Task<ApiResult<CurrentUserResponse>> GetCurrentUserAsync(
        CancellationToken cancellationToken = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, "auth/me");
        return await _responseReader.SendAsync<CurrentUserResponse>(message, cancellationToken);
    }
}
