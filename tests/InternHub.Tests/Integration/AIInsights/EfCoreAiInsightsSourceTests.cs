using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Infrastructure.AI.Insights;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static InternHub.Tests.Integration.AIInsights.SyntheticHistory;

namespace InternHub.Tests.Integration.AIInsights;

[Collection("Integration")]
public sealed class EfCoreAiInsightsSourceTests : IDisposable
{
    private static readonly DateTime FromUtc = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ToUtc = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTime MidPeriod = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly InternHubDbContext _queryContext;

    public EfCoreAiInsightsSourceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _queryContext = CreateDbContext();
        _queryContext.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _queryContext.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Given_StoredHistory_When_LoadingAggregates_Then_ReturnsCountsFromSqlite()
    {
        // Arrange
        await SeedAsync(
            Evaluation(1, 1, MidPeriod, "Docker", "SQL"),
            Evaluation(1, 2, MidPeriod, "docker"),
            Evaluation(2, 1, MidPeriod, " DOCKER "));
        var source = CreateSource();

        // Act
        var snapshot = await source.LoadAggregatesAsync(FromUtc, ToUtc, CancellationToken.None);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(3);
        snapshot.DistinctContributors.Should().Be(2);
        snapshot.Skills.Should().Equal(
            new AiSkillAggregateRow("docker", 3, 2),
            new AiSkillAggregateRow("sql", 1, 1));
    }

    [Fact]
    public async Task Given_EvaluationsAtPeriodBounds_When_LoadingAggregates_Then_IncludesStartAndExcludesEnd()
    {
        // Arrange
        await SeedAsync(
            Evaluation(1, 1, FromUtc, "at-start"),
            Evaluation(2, 1, FromUtc.AddTicks(-1), "before-start"),
            Evaluation(3, 1, ToUtc.AddTicks(-10), "before-end"),
            Evaluation(4, 1, ToUtc, "at-end"));
        var source = CreateSource();

        // Act
        var snapshot = await source.LoadAggregatesAsync(FromUtc, ToUtc, CancellationToken.None);

        // Assert
        snapshot.Skills.Select(row => row.Skill).Should().Equal("at-start", "before-end");
    }

    [Fact]
    public async Task Given_ExpiredAndDuplicateHistory_When_LoadingAggregates_Then_CountsOnlyLatestUnexpiredEvaluation()
    {
        // Arrange
        await SeedAsync(
            Evaluation(1, 1, MidPeriod.AddDays(-2), "docker"),
            Evaluation(1, 1, MidPeriod, "sql"),
            Evaluation(2, 1, MidPeriod, NowUtc.UtcDateTime, "expired-now"),
            Evaluation(3, 1, MidPeriod, NowUtc.UtcDateTime.AddSeconds(1), "still-valid"));
        var source = CreateSource();

        // Act
        var snapshot = await source.LoadAggregatesAsync(FromUtc, ToUtc, CancellationToken.None);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(2);
        snapshot.DistinctContributors.Should().Be(2);
        snapshot.Skills.Should().Equal(
            new AiSkillAggregateRow("sql", 1, 1),
            new AiSkillAggregateRow("still-valid", 1, 1));
    }

    [Fact]
    public async Task Given_EmptyHistory_When_LoadingAggregates_Then_ReturnsEmptySnapshot()
    {
        // Arrange
        var source = CreateSource();

        // Act
        var snapshot = await source.LoadAggregatesAsync(FromUtc, ToUtc, CancellationToken.None);

        // Assert
        snapshot.Should().BeEquivalentTo(new AiAggregateSnapshot(0, 0, Array.Empty<AiSkillAggregateRow>()));
    }

    private EfCoreAiInsightsSource CreateSource() =>
        new(_queryContext, new FixedTimeProvider(NowUtc), new AiInsightsObservationAggregator());

    private InternHubDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<InternHubDbContext>().UseSqlite(_connection).Options);

    private async Task SeedAsync(params AiEvaluationHistory[] histories)
    {
        await using var db = CreateDbContext();
        db.AiEvaluationHistories.AddRange(histories);
        await db.SaveChangesAsync();
    }
}
