using FluentAssertions;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Infrastructure.AI.Insights;

namespace InternHub.Tests.Unit.AIInsights.Infrastructure;

public sealed class AiInsightsObservationAggregatorTests
{
    private static readonly DateTime FromUtc = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime ToUtc = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime NowUtc = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime FarExpiry = new(2027, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime MidPeriod = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly AiInsightsObservationAggregator _aggregator = new();

    [Fact]
    public void Given_DistinctEvaluations_When_Aggregating_Then_CountsEvaluationsContributorsAndSkills()
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod, "Docker", "SQL"),
            Observation(2, student: 1, offer: 2, MidPeriod, "Docker"),
            Observation(3, student: 2, offer: 1, MidPeriod, "docker")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(3);
        snapshot.DistinctContributors.Should().Be(2);
        snapshot.Skills.Should().Equal(
            new AiSkillAggregateRow("docker", 3, 2),
            new AiSkillAggregateRow("sql", 1, 1));
    }

    [Fact]
    public void Given_RepeatedEvaluationForSameStudentAndOffer_When_Aggregating_Then_KeepsOnlyLatestEvaluation()
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod.AddDays(-5), "docker"),
            Observation(2, student: 1, offer: 1, MidPeriod, "sql"),
            Observation(3, student: 1, offer: 1, MidPeriod.AddDays(-10), "rust")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(1);
        snapshot.DistinctContributors.Should().Be(1);
        snapshot.Skills.Should().Equal(new AiSkillAggregateRow("sql", 1, 1));
    }

    [Fact]
    public void Given_DuplicatesWithSameTimestamp_When_Aggregating_Then_PicksHigherEvaluationIdDeterministically()
    {
        // Arrange
        var observations = new[]
        {
            Observation(7, student: 1, offer: 1, MidPeriod, "sql"),
            Observation(9, student: 1, offer: 1, MidPeriod, "docker")
        };

        // Act
        var forward = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);
        var backward = _aggregator.Aggregate(Enumerable.Reverse(observations), FromUtc, ToUtc, NowUtc);

        // Assert
        forward.Skills.Should().Equal(new AiSkillAggregateRow("docker", 1, 1));
        backward.Should().BeEquivalentTo(forward, options => options.WithStrictOrdering());
    }

    [Theory]
    [InlineData("2026-11-01T00:00:00", true)]
    [InlineData("2026-10-31T23:59:59", false)]
    [InlineData("2026-11-30T23:59:59", true)]
    [InlineData("2026-12-01T00:00:00", false)]
    public void Given_EvaluationNearPeriodBounds_When_Aggregating_Then_UsesHalfOpenInterval(
        string evaluatedAt,
        bool expectedIncluded)
    {
        // Arrange
        var evaluatedAtUtc = DateTime.SpecifyKind(DateTime.Parse(evaluatedAt, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);
        var observations = new[] { Observation(1, student: 1, offer: 1, evaluatedAtUtc, "docker") };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        (snapshot.EligibleEvaluations == 1).Should().Be(expectedIncluded);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void Given_ExpiryAroundNow_When_Aggregating_Then_ExcludesExpiredEvaluations(
        int secondsAfterNow,
        bool expectedIncluded)
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod, NowUtc.AddSeconds(secondsAfterNow), "docker")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        (snapshot.EligibleEvaluations == 1).Should().Be(expectedIncluded);
    }

    [Fact]
    public void Given_ExpiredLatestEvaluation_When_Aggregating_Then_FallsBackToOlderValidEvaluation()
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod.AddDays(-3), "docker"),
            Observation(2, student: 1, offer: 1, MidPeriod, NowUtc, "sql")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.Skills.Should().Equal(new AiSkillAggregateRow("docker", 1, 1));
    }

    [Fact]
    public void Given_RepeatedAndMalformedSkillsInOneEvaluation_When_Aggregating_Then_CountsEachValidSkillOnce()
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod, "Docker", " docker ", "DOCKER", "", "someone@example.com", "<b>")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(1);
        snapshot.Skills.Should().Equal(new AiSkillAggregateRow("docker", 1, 1));
    }

    [Fact]
    public void Given_EvaluationWithoutValidSkills_When_Aggregating_Then_StillCountsAsEligibleEvaluation()
    {
        // Arrange
        var observations = new[]
        {
            Observation(1, student: 1, offer: 1, MidPeriod),
            Observation(2, student: 2, offer: 1, MidPeriod, "docker")
        };

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(2);
        snapshot.DistinctContributors.Should().Be(2);
        snapshot.Skills.Should().Equal(new AiSkillAggregateRow("docker", 1, 1));
    }

    [Fact]
    public void Given_NoObservations_When_Aggregating_Then_ReturnsEmptySnapshot()
    {
        // Arrange
        var observations = Array.Empty<AiInsightsObservation>();

        // Act
        var snapshot = _aggregator.Aggregate(observations, FromUtc, ToUtc, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(0);
        snapshot.DistinctContributors.Should().Be(0);
        snapshot.Skills.Should().BeEmpty();
    }

    private static AiInsightsObservation Observation(
        int evaluation,
        int student,
        int offer,
        DateTime evaluatedAtUtc,
        params string[] missingSkills) =>
        Observation(evaluation, student, offer, evaluatedAtUtc, FarExpiry, missingSkills);

    private static AiInsightsObservation Observation(
        int evaluation,
        int student,
        int offer,
        DateTime evaluatedAtUtc,
        DateTime expiresAtUtc,
        params string[] missingSkills) =>
        new(
            new Guid($"e0000000-0000-0000-0000-{evaluation:D12}"),
            new Guid($"5a000000-0000-0000-0000-{student:D12}"),
            new Guid($"0f000000-0000-0000-0000-{offer:D12}"),
            evaluatedAtUtc,
            expiresAtUtc,
            missingSkills);
}
