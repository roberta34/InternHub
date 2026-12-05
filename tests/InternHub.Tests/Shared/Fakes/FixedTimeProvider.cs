namespace InternHub.Tests.Shared.Fakes;

/// <summary>
/// A clock that always returns the same UTC instant. For new tests; the older per-file copies
/// are left as they are.
/// </summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _utcNow;

    public FixedTimeProvider(DateTimeOffset utcNow)
    {
        _utcNow = utcNow.ToUniversalTime();
    }

    public FixedTimeProvider(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The fixed time must be a UTC DateTime.", nameof(utcNow));
        }

        _utcNow = new DateTimeOffset(utcNow);
    }

    public int UtcNowCalls { get; private set; }

    public DateTime UtcDateTime => _utcNow.UtcDateTime;

    public override DateTimeOffset GetUtcNow()
    {
        UtcNowCalls++;
        return _utcNow;
    }
}
