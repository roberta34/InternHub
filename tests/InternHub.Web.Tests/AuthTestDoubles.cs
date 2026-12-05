using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using Microsoft.JSInterop;

namespace InternHub.Web.Tests;

internal sealed class InMemoryTokenStore(StoredAccessToken? initialToken = null) : ITokenStore
{
    private readonly object _gate = new();
    private StoredAccessToken? _token = initialToken;

    public int ConditionalClearCount { get; private set; }

    public Task<StoredAccessToken?> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(_token);
        }
    }

    public Task SaveAsync(StoredAccessToken token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _token = token;
            return Task.CompletedTask;
        }
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _token = null;
            return Task.CompletedTask;
        }
    }

    public Task<bool> ClearIfCurrentAsync(
        string expectedAccessToken,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (_token is null ||
                !string.Equals(_token.AccessToken, expectedAccessToken, StringComparison.Ordinal))
            {
                return Task.FromResult(false);
            }

            _token = null;
            ConditionalClearCount++;
            return Task.FromResult(true);
        }
    }
}

internal sealed class StubAuthApi : IAuthApi
{
    public Func<LoginRequest, CancellationToken, Task<ApiResult<LoginResponse>>> Login { get; set; } =
        (_, _) => Task.FromResult(ApiResult<LoginResponse>.Success(
            new LoginResponse("Bearer", "opaque-session-token", 3600, "not-stored-refresh-token")));

    public Func<RegisterStudentRequest, CancellationToken, Task<ApiResult<RegisterStudentResponse>>> Register { get; set; } =
        (_, _) => Task.FromResult(ApiResult<RegisterStudentResponse>.Success(
            new RegisterStudentResponse(Guid.NewGuid(), Guid.NewGuid(), "new@demo.test", "Student")));

    public Func<CancellationToken, Task<ApiResult<CurrentUserResponse>>> CurrentUser { get; set; } =
        _ => Task.FromResult(ApiResult<CurrentUserResponse>.Success(StudentProfile()));

    public Task<ApiResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default) =>
        Login(request, cancellationToken);

    public Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default) =>
        Register(request, cancellationToken);

    public Task<ApiResult<CurrentUserResponse>> GetCurrentUserAsync(
        CancellationToken cancellationToken = default) =>
        CurrentUser(cancellationToken);

    public static CurrentUserResponse StudentProfile() => new(
        Guid.Parse("17070001-0000-4000-8000-000000000001"),
        "Student",
        Guid.Parse("17070002-0000-4000-8000-000000000001"),
        null,
        "Demo Student 01",
        "student01@demo.test");
}

internal sealed class StubAuthSessionService : IAuthSessionService
{
    public Func<LoginRequest, CancellationToken, Task<ApiResult<CurrentUserState>>> Login { get; set; } =
        (_, _) => Task.FromResult(ApiResult<CurrentUserState>.Failure(
            new ApiError(ApiErrorType.Unauthorized, "Invalid email or password.")));

    public Func<RegisterStudentRequest, CancellationToken, Task<ApiResult<RegisterStudentResponse>>> Register { get; set; } =
        (_, _) => Task.FromResult(ApiResult<RegisterStudentResponse>.Success(
            new RegisterStudentResponse(Guid.NewGuid(), Guid.NewGuid(), "new@demo.test", "Student")));

    public int LogoutCount { get; private set; }
    public int LoginCount { get; private set; }
    public int RegisterCount { get; private set; }
    public LoginRequest? LastLoginRequest { get; private set; }
    public RegisterStudentRequest? LastRegisterRequest { get; private set; }

    public Task<ApiResult<CurrentUserState>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        LoginCount++;
        LastLoginRequest = request;
        return Login(request, cancellationToken);
    }

    public Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        RegisterCount++;
        LastRegisterRequest = request;
        return Register(request, cancellationToken);
    }

    public Task<ApiResult<CurrentUserState>> RestoreAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult<CurrentUserState>.Success(CurrentUserState.Anonymous));

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LogoutCount++;
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryJsRuntime : IJSRuntime
{
    public Dictionary<string, string> Storage { get; } = new(StringComparer.Ordinal);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        try
        {
            return InvokeAsync<TValue>(identifier, CancellationToken.None, args);
        }
        catch (JSException exception)
        {
            throw new InvalidOperationException("The test JS runtime failed.", exception);
        }
    }

    public ValueTask<TValue> InvokeAsync<TValue>(
        string identifier,
        CancellationToken cancellationToken,
        object?[]? args)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = args?[0]?.ToString() ?? string.Empty;
            object? result = null;
            switch (identifier)
            {
                case "sessionStorage.getItem":
                    Storage.TryGetValue(key, out var storedValue);
                    result = storedValue;
                    break;
                case "sessionStorage.setItem":
                    Storage[key] = args![1]!.ToString()!;
                    break;
                case "sessionStorage.removeItem":
                    Storage.Remove(key);
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected JS interop call: {identifier}");
            }

            return ValueTask.FromResult(result is null ? default! : (TValue)result);
        }
        catch (JSException exception)
        {
            throw new InvalidOperationException("The test JS runtime failed.", exception);
        }
    }
}
