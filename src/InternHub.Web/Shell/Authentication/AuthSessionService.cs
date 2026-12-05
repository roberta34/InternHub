using System.Net;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public sealed class AuthSessionService(
    IAuthApi authApi,
    ITokenStore tokenStore,
    AuthenticatedCurrentUserContext currentUserContext) : IAuthSessionService
{
    private readonly IAuthApi _authApi = authApi;
    private readonly ITokenStore _tokenStore = tokenStore;
    private readonly AuthenticatedCurrentUserContext _currentUserContext = currentUserContext;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<ApiResult<CurrentUserState>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var login = await _authApi.LoginAsync(request, cancellationToken);
            if (!login.IsSuccess)
            {
                return CopyFailure<CurrentUserState, LoginResponse>(login);
            }

            if (!TryCreateStoredToken(login.Value!, out var storedToken))
            {
                return InvalidSession<CurrentUserState>();
            }

            await _tokenStore.SaveAsync(storedToken, cancellationToken);
            var profile = await _authApi.GetCurrentUserAsync(cancellationToken);
            if (!profile.IsSuccess)
            {
                await _tokenStore.ClearIfCurrentAsync(storedToken.AccessToken, cancellationToken);
                _currentUserContext.Clear();
                return CopyFailure<CurrentUserState, CurrentUserResponse>(profile);
            }

            var mapped = CurrentUserProfileMapper.Map(profile.Value!);
            if (!mapped.IsSuccess)
            {
                await _tokenStore.ClearIfCurrentAsync(storedToken.AccessToken, cancellationToken);
                _currentUserContext.Clear();
                return mapped;
            }

            _currentUserContext.SetCurrentUser(mapped.Value!);
            return mapped;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await _authApi.RegisterStudentAsync(request, cancellationToken);
    }

    public async Task<ApiResult<CurrentUserState>> RestoreAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            StoredAccessToken? token;
            try
            {
                token = await _tokenStore.GetAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidDataException or System.Text.Json.JsonException)
            {
                await _tokenStore.ClearAsync(cancellationToken);
                _currentUserContext.Clear();
                return InvalidSession<CurrentUserState>();
            }

            if (token is null)
            {
                _currentUserContext.Clear();
                return ApiResult<CurrentUserState>.Success(CurrentUserState.Anonymous);
            }

            if (!IsValidToken(token) || token.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                await _tokenStore.ClearIfCurrentAsync(token.AccessToken, cancellationToken);
                _currentUserContext.Clear();
                return ApiResult<CurrentUserState>.Success(CurrentUserState.Anonymous);
            }

            var profile = await _authApi.GetCurrentUserAsync(cancellationToken);
            if (!profile.IsSuccess)
            {
                return CopyFailure<CurrentUserState, CurrentUserResponse>(profile);
            }

            var mapped = CurrentUserProfileMapper.Map(profile.Value!);
            if (!mapped.IsSuccess)
            {
                await _tokenStore.ClearIfCurrentAsync(token.AccessToken, cancellationToken);
                _currentUserContext.Clear();
                return mapped;
            }

            _currentUserContext.SetCurrentUser(mapped.Value!);
            return mapped;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await _tokenStore.ClearAsync(cancellationToken);
            _currentUserContext.Clear();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool TryCreateStoredToken(
        LoginResponse response,
        out StoredAccessToken storedToken)
    {
        storedToken = null!;
        if (!IsValidToken(response) || response.ExpiresIn <= 0)
        {
            return false;
        }

        try
        {
            storedToken = new StoredAccessToken(
                response.AccessToken,
                "Bearer",
                DateTimeOffset.UtcNow.AddSeconds(response.ExpiresIn));
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool IsValidToken(LoginResponse? response) =>
        response is not null &&
        !string.IsNullOrWhiteSpace(response.AccessToken) &&
        !response.AccessToken.Any(char.IsControl) &&
        !response.AccessToken.Any(char.IsWhiteSpace) &&
        string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidToken(StoredAccessToken token) =>
        !string.IsNullOrWhiteSpace(token.AccessToken) &&
        !token.AccessToken.Any(char.IsControl) &&
        !token.AccessToken.Any(char.IsWhiteSpace) &&
        string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) &&
        token.ExpiresAt != default;

    private static ApiResult<T> InvalidSession<T>() =>
        ApiResult<T>.Failure(new ApiError(
            ApiErrorType.Contract,
            "The API returned an invalid authentication session."));

    private static ApiResult<TTarget> CopyFailure<TTarget, TSource>(
        ApiResult<TSource> result) =>
        ApiResult<TTarget>.Failure(result.Error!, result.Metadata);
}
