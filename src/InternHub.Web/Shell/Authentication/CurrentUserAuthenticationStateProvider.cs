using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace InternHub.Web.Shell.Authentication;

public sealed class CurrentUserAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly ICurrentUserContext _currentUserContext;

    public CurrentUserAuthenticationStateProvider(ICurrentUserContext currentUserContext)
    {
        _currentUserContext = currentUserContext;
        _currentUserContext.CurrentUserChanged += OnCurrentUserChanged;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        Task.FromResult(CreateAuthenticationState(_currentUserContext.CurrentUser));

    public void Dispose()
    {
        _currentUserContext.CurrentUserChanged -= OnCurrentUserChanged;
    }

    private void OnCurrentUserChanged(object? sender, EventArgs eventArgs)
    {
        NotifyAuthenticationStateChanged(Task.FromResult(
            CreateAuthenticationState(_currentUserContext.CurrentUser)));
    }

    private static AuthenticationState CreateAuthenticationState(CurrentUserState user)
    {
        if (!user.IsAuthenticated)
        {
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        var claims = new List<Claim>();

        if (!string.IsNullOrWhiteSpace(user.DisplayName))
        {
            claims.Add(new Claim(ClaimTypes.Name, user.DisplayName));
        }

        if (user.AccountId is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, user.AccountId.Value.ToString()));
        }

        if (user.Role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, user.Role.Value.ToString()));
        }

        if (user.StudentId is not null)
        {
            claims.Add(new Claim("student_id", user.StudentId.Value.ToString()));
        }

        if (user.RecruiterId is not null)
        {
            claims.Add(new Claim("recruiter_id", user.RecruiterId.Value.ToString()));
        }

        var identity = new ClaimsIdentity(claims, "InternHubCurrentUser");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }
}
