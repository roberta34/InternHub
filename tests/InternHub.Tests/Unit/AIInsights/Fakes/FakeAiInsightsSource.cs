using InternHub.Api.Features.AIInsights.Sources;

namespace InternHub.Tests.Unit.AIInsights.Fakes;

internal sealed class FakeAiInsightsSource : IAiInsightsSource
{
    private static readonly AiAggregateSnapshot EmptySnapshot =
        new(0, 0, Array.Empty<AiSkillAggregateRow>());

    private readonly Dictionary<DateTime, AiAggregateSnapshot> _snapshotsByStart = new();
    private readonly List<(DateTime FromUtc, DateTime ToUtc)> _requestedPeriods = new();

    public int LoadCalls { get; private set; }

    public IReadOnlyList<(DateTime FromUtc, DateTime ToUtc)> RequestedPeriods => _requestedPeriods;

    // snapshot-ul se alege dupa inceputul perioadei cerute; altfel vine gol
    public FakeAiInsightsSource WithSnapshot(DateTime fromUtc, AiAggregateSnapshot snapshot)
    {
        _snapshotsByStart[fromUtc] = snapshot;
        return this;
    }

    public Task<AiAggregateSnapshot> LoadAggregatesAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        LoadCalls++;
        _requestedPeriods.Add((fromUtc, toUtc));

        return Task.FromResult(_snapshotsByStart.GetValueOrDefault(fromUtc, EmptySnapshot));
    }
}
