namespace InternHub.Tests.Unit.AIInsights.Fakes;

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public int UtcNowCalls { get; private set; }

    public override DateTimeOffset GetUtcNow()
    {
        UtcNowCalls++;
        return utcNow;
    }
}
