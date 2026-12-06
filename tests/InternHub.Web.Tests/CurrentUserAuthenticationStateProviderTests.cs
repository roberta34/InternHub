using FluentAssertions;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class CurrentUserAuthenticationStateProviderTests
{
    [Fact]
    public async Task Given_AnonymousContext_When_ReadingAuthenticationState_Then_PrincipalIsAnonymous()
    {
        var currentUser = new MutableCurrentUserContext();
        using var provider = new CurrentUserAuthenticationStateProvider(currentUser);

        var authenticationState = await provider.GetAuthenticationStateAsync();

        authenticationState.User.Identity!.IsAuthenticated.Should().BeFalse();
    }

    [Fact]
    public async Task Given_LoginAndLogoutChanges_When_ContextNotifies_Then_AuthenticationStateNotifies()
    {
        var currentUser = new MutableCurrentUserContext();
        using var provider = new CurrentUserAuthenticationStateProvider(currentUser);
        Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? changedState = null;
        provider.AuthenticationStateChanged += state => changedState = state;

        currentUser.SetCurrentUser(
            new CurrentUserState(true, "Recruiter name", UserRole.Recruiter));

        changedState.Should().NotBeNull();
        var authenticated = await changedState!;
        authenticated.User.Identity!.IsAuthenticated.Should().BeTrue();
        authenticated.User.Identity.Name.Should().Be("Recruiter name");
        authenticated.User.IsInRole(nameof(UserRole.Recruiter)).Should().BeTrue();

        currentUser.SetCurrentUser(CurrentUserState.Anonymous);

        var anonymous = await changedState!;
        anonymous.User.Identity!.IsAuthenticated.Should().BeFalse();
    }
}
