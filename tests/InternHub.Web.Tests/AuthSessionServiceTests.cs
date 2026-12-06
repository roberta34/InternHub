using System.Net;
using FluentAssertions;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class AuthSessionServiceTests
{
    [Fact]
    public async Task Given_ValidLogin_When_Completed_Then_StoresAccessTokenAndAuthenticates()
    {
        var api = new StubAuthApi();
        var tokenStore = new InMemoryTokenStore();
        var userContext = new AuthenticatedCurrentUserContext();
        var service = new AuthSessionService(api, tokenStore, userContext);

        var result = await service.LoginAsync(new LoginRequest("student01@demo.test", "synthetic"));

        result.IsSuccess.Should().BeTrue();
        userContext.CurrentUser.Role.Should().Be(UserRole.Student);
        var savedToken = await tokenStore.GetAsync();
        savedToken!.AccessToken.Should().Be("opaque-session-token");
        savedToken.TokenType.Should().Be("Bearer");
        savedToken.ExpiresAt.Should().BeAfter(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Given_InvalidLogin_When_Completed_Then_PreservesExistingSession()
    {
        var existingToken = Token("previous-token");
        var api = new StubAuthApi
        {
            Login = (_, _) => Task.FromResult(ApiResult<LoginResponse>.Failure(
                new ApiError(ApiErrorType.Unauthorized, "Invalid credentials.", HttpStatusCode.Unauthorized)))
        };
        var tokenStore = new InMemoryTokenStore(existingToken);
        var authenticatedUser = CurrentUserProfileMapper.Map(StubAuthApi.StudentProfile()).Value!;
        var userContext = new AuthenticatedCurrentUserContext();
        userContext.SetCurrentUser(authenticatedUser);
        var service = new AuthSessionService(api, tokenStore, userContext);

        var result = await service.LoginAsync(new LoginRequest("wrong@demo.test", "wrong"));

        result.Error!.Type.Should().Be(ApiErrorType.Unauthorized);
        (await tokenStore.GetAsync()).Should().Be(existingToken);
        userContext.CurrentUser.Should().Be(authenticatedUser);
    }

    [Fact]
    public async Task Given_Registration_When_Completed_Then_DoesNotCreateAuthenticatedSession()
    {
        var tokenStore = new InMemoryTokenStore();
        var userContext = new AuthenticatedCurrentUserContext();
        var service = new AuthSessionService(new StubAuthApi(), tokenStore, userContext);

        var result = await service.RegisterStudentAsync(
            new RegisterStudentRequest("Demo Name", "new@demo.test", "synthetic"));

        result.IsSuccess.Should().BeTrue();
        userContext.CurrentUser.IsAuthenticated.Should().BeFalse();
        (await tokenStore.GetAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Given_AuthenticatedSession_When_LoggedOut_Then_ClearsTokenAndNotifiesContext()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-session-token"));
        var userContext = new AuthenticatedCurrentUserContext();
        userContext.SetCurrentUser(CurrentUserProfileMapper.Map(StubAuthApi.StudentProfile()).Value!);
        var service = new AuthSessionService(new StubAuthApi(), tokenStore, userContext);

        await service.LogoutAsync();

        (await tokenStore.GetAsync()).Should().BeNull();
        userContext.CurrentUser.Should().Be(CurrentUserState.Anonymous);
    }

    [Fact]
    public async Task Given_SavedSession_When_Restored_Then_RevalidatesThroughCurrentUser()
    {
        var api = new StubAuthApi();
        var tokenStore = new InMemoryTokenStore(Token("opaque-session-token"));
        var userContext = new AuthenticatedCurrentUserContext();
        var service = new AuthSessionService(api, tokenStore, userContext);

        var result = await service.RestoreAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value!.Role.Should().Be(UserRole.Student);
        userContext.CurrentUser.IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task Given_ExpiredSession_When_Restored_Then_ClearsWithoutCallingCurrentUser()
    {
        var api = new StubAuthApi
        {
            CurrentUser = _ => throw new InvalidOperationException("Expired token must not be sent.")
        };
        var tokenStore = new InMemoryTokenStore(Token(
            "expired-token",
            DateTimeOffset.UtcNow.AddSeconds(-1)));
        var userContext = new AuthenticatedCurrentUserContext();
        var service = new AuthSessionService(api, tokenStore, userContext);

        var result = await service.RestoreAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value!.IsAuthenticated.Should().BeFalse();
        (await tokenStore.GetAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Given_InvalidIdentityFromCurrentUser_When_Restored_Then_ClearsSession()
    {
        var api = new StubAuthApi
        {
            CurrentUser = _ => Task.FromResult(ApiResult<CurrentUserResponse>.Success(
                new CurrentUserResponse(Guid.NewGuid(), "Recruiter", Guid.NewGuid(), null, null, null)))
        };
        var tokenStore = new InMemoryTokenStore(Token("opaque-session-token"));
        var userContext = new AuthenticatedCurrentUserContext();
        var service = new AuthSessionService(api, tokenStore, userContext);

        var result = await service.RestoreAsync();

        result.IsSuccess.Should().BeFalse();
        result.Error!.Type.Should().Be(ApiErrorType.Contract);
        (await tokenStore.GetAsync()).Should().BeNull();
        userContext.CurrentUser.IsAuthenticated.Should().BeFalse();
    }

    private static StoredAccessToken Token(
        string accessToken,
        DateTimeOffset? expiresAt = null) =>
        new(accessToken, "Bearer", expiresAt ?? DateTimeOffset.UtcNow.AddHours(1));
}
