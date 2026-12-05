namespace InternHub.Web.Shell.Authentication;

public sealed class AnonymousCurrentUserContext : ICurrentUserContext
{
    public CurrentUserState CurrentUser => CurrentUserState.Anonymous;

    public event EventHandler? CurrentUserChanged
    {
        add { }
        remove { }
    }
}
