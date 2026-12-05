namespace InternHub.Web.Shared.Components;

/// <summary>Scoped publisher for transient, explicitly dismissed application notifications.</summary>
public sealed class ToastService
{
    private readonly List<ToastMessage> _messages = [];
    private long _nextId;

    /// <summary>Raised when a toast is added or dismissed.</summary>
    public event EventHandler? Changed;

    /// <summary>Current notifications for the active scoped UI.</summary>
    public IReadOnlyList<ToastMessage> Messages => _messages;

    /// <summary>Publishes a success notification.</summary>
    public long Success(string message) => Add(message, AlertVariant.Success);

    /// <summary>Publishes an informational notification.</summary>
    public long Info(string message) => Add(message, AlertVariant.Info);

    /// <summary>Publishes a warning notification.</summary>
    public long Warning(string message) => Add(message, AlertVariant.Warning);

    /// <summary>Publishes an error notification.</summary>
    public long Error(string message) => Add(message, AlertVariant.Error);

    /// <summary>Dismisses a notification by its returned identifier.</summary>
    public void Dismiss(long id)
    {
        if (_messages.RemoveAll(message => message.Id == id) > 0)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private long Add(string message, AlertVariant variant)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var id = ++_nextId;
        _messages.Add(new ToastMessage(id, message, variant));
        Changed?.Invoke(this, EventArgs.Empty);
        return id;
    }
}
