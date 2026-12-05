namespace InternHub.Web.Shell.Authentication;

public interface ICurrentUserContext
{
    CurrentUserState CurrentUser { get; }

    event EventHandler? CurrentUserChanged;
}
