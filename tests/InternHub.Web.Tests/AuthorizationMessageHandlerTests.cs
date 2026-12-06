using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class AuthorizationMessageHandlerTests
{
    [Fact]
    public async Task Given_ProtectedSameOriginApiRequest_When_SessionIsValid_Then_AttachesBearerToken()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-access-token"));
        var userContext = AuthenticatedContext();
        AuthenticationHeaderValue? authorization = null;
        using var client = CreateClient(tokenStore, userContext, (request, _) =>
        {
            authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var response = await client.GetAsync("auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        authorization!.Scheme.Should().Be("Bearer");
        authorization.Parameter.Should().Be("opaque-access-token");
    }

    [Fact]
    public async Task Given_PublicOrUntrustedRequest_When_SessionExists_Then_DoesNotAttachBearerToken()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-access-token"));
        var userContext = AuthenticatedContext();
        var receivedAuthorization = new List<AuthenticationHeaderValue?>();
        using var client = CreateClient(tokenStore, userContext, (request, _) =>
        {
            receivedAuthorization.Add(request.Headers.Authorization);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var loginResponse = await client.GetAsync("auth/login/");
        using var registerResponse = await client.PostAsync("auth/register-student", null);
        using var apiStaticResponse = await client.GetAsync("assets/app.js");
        using var staticResponse = await client.GetAsync(
            new Uri("https://internhub.test/site.css"));
        using var apiVersionLookalikeResponse = await client.GetAsync(
            new Uri("https://internhub.test/api/v10/offers"));
        using var externalResponse = await client.GetAsync(
            new Uri("https://external.test/api/v1/offers"));

        receivedAuthorization.Should().HaveCount(6);
        receivedAuthorization.Should().OnlyContain(value => value == null);
        (await tokenStore.GetAsync()).Should().NotBeNull();
        userContext.CurrentUser.IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task Given_LoginReturns401_When_SessionExists_Then_PreservesSession()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-access-token"));
        var userContext = AuthenticatedContext();
        using var client = CreateClient(
            tokenStore,
            userContext,
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));

        using var response = await client.PostAsync("auth/login", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await tokenStore.GetAsync()).Should().NotBeNull();
        userContext.CurrentUser.IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task Given_ProtectedRequestReturns403_When_SessionExists_Then_PreservesSession()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-access-token"));
        var userContext = AuthenticatedContext();
        using var client = CreateClient(
            tokenStore,
            userContext,
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));

        using var response = await client.GetAsync("offers");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await tokenStore.GetAsync()).Should().NotBeNull();
        userContext.CurrentUser.IsAuthenticated.Should().BeTrue();
    }

    [Fact]
    public async Task Given_ConcurrentProtected401Responses_When_Received_Then_ClearsSessionOnce()
    {
        var tokenStore = new InMemoryTokenStore(Token("opaque-access-token"));
        var userContext = AuthenticatedContext();
        var stateChanges = 0;
        var requestsArrived = 0;
        var allRequestsArrived = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        userContext.CurrentUserChanged += (_, _) => stateChanges++;
        using var provider = new CurrentUserAuthenticationStateProvider(userContext);
        using var client = CreateClient(tokenStore, userContext, async (_, cancellationToken) =>
        {
            if (Interlocked.Increment(ref requestsArrived) == 2)
            {
                allRequestsArrived.TrySetResult(true);
            }

            await allRequestsArrived.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });

        var responses = await Task.WhenAll(
            client.GetAsync("auth/me"),
            client.GetAsync("auth/me"));
        using var first = responses[0];
        using var second = responses[1];

        first.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        second.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await tokenStore.GetAsync()).Should().BeNull();
        tokenStore.ConditionalClearCount.Should().Be(1);
        userContext.CurrentUser.IsAuthenticated.Should().BeFalse();
        stateChanges.Should().Be(1);
    }

    [Fact]
    public async Task Given_ExpiredToken_When_ProtectedRequestRuns_Then_ClearsAndDoesNotAttachToken()
    {
        var tokenStore = new InMemoryTokenStore(Token(
            "expired-token",
            DateTimeOffset.UtcNow.AddSeconds(-1)));
        var userContext = AuthenticatedContext();
        AuthenticationHeaderValue? authorization = null;
        using var client = CreateClient(tokenStore, userContext, (request, _) =>
        {
            authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var response = await client.GetAsync("offers");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        authorization.Should().BeNull();
        (await tokenStore.GetAsync()).Should().BeNull();
        userContext.CurrentUser.IsAuthenticated.Should().BeFalse();
    }

    private static HttpClient CreateClient(
        ITokenStore tokenStore,
        AuthenticatedCurrentUserContext userContext,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new AuthorizationMessageHandler(
            tokenStore,
            userContext,
            new ApiClientOptions(new Uri("https://internhub.test/api/v1/"), UseMocks: false),
            new DelegateHandler(send)))
        {
            BaseAddress = new Uri("https://internhub.test/api/v1/")
        };

    private static AuthenticatedCurrentUserContext AuthenticatedContext()
    {
        var context = new AuthenticatedCurrentUserContext();
        context.SetCurrentUser(CurrentUserProfileMapper.Map(StubAuthApi.StudentProfile()).Value!);
        return context;
    }

    private static StoredAccessToken Token(
        string accessToken,
        DateTimeOffset? expiresAt = null) =>
        new(accessToken, "Bearer", expiresAt ?? DateTimeOffset.UtcNow.AddHours(1));

    private sealed class DelegateHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) :
        HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
