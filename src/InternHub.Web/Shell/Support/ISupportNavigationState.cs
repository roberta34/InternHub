namespace InternHub.Web.Shell.Support;

public interface ISupportNavigationState
{
    SupportNavigationStatus Status { get; }

    event EventHandler? StateChanged;
}
