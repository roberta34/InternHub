namespace InternHub.Web.Shell.Authentication;

public sealed class AuthenticatedCurrentUserContext : ICurrentUserContext
{
    private CurrentUserState _currentUser = CurrentUserState.Anonymous;

    public CurrentUserState CurrentUser => _currentUser;

    public event EventHandler? CurrentUserChanged;

    public void SetCurrentUser(CurrentUserState user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (_currentUser == user)
        {
            return;
        }

        _currentUser = user;
        CurrentUserChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Clear() => SetCurrentUser(CurrentUserState.Anonymous);
}
