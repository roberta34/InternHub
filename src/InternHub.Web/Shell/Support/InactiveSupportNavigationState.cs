namespace InternHub.Web.Shell.Support;

public sealed class InactiveSupportNavigationState : ISupportNavigationState
{
    public SupportNavigationStatus Status => SupportNavigationStatus.Inactive;

    public event EventHandler? StateChanged
    {
        add { }
        remove { }
    }
}
