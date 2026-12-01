using FluentAssertions;
using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.Sources;
using static InternHub.Tests.Unit.AIInsights.Calculation.SkillGapSnapshotFactory;

namespace InternHub.Tests.Unit.AIInsights.Calculation;

public sealed class SkillGapInsightsCalculatorTests
{
    private readonly SkillGapInsightsCalculator _calculator = new();

    [Fact]
    public void Given_SufficientCohort_When_Calculating_Then_ReturnsFrequencyAndSmoothedRatePerSkill()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("sql", 10, 10), Row("docker", 12, 10));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Availability.Should().Be(InsightsAvailability.Available);
        report.PreviousPeriodAvailability.Should().BeNull();
        report.EligibleEvaluations.Should().Be(20);
        report.DistinctContributors.Should().Be(12);
        report.SuppressedSkillCount.Should().Be(0);
        report.Skills.Should().Equal(
            new SkillGapInsight("docker", 12, 10, 0.6, 0.5909, null, null, SkillGapTrend.NotComparable),
            new SkillGapInsight("sql", 10, 10, 0.5, 0.5, null, null, SkillGapTrend.NotComparable));
    }

    [Theory]
    [InlineData(9, InsightsAvailability.InsufficientData)]
    [InlineData(10, InsightsAvailability.Available)]
    [InlineData(11, InsightsAvailability.Available)]
    public void Given_DistinctContributorsAroundThreshold_When_Calculating_Then_AppliesGlobalCohortThreshold(
        int distinctContributors,
        InsightsAvailability expectedAvailability)
    {
        // Arrange
        var current = Snapshot(distinctContributors, distinctContributors, Row("sql", 9, 9));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Availability.Should().Be(expectedAvailability);
    }

    [Fact]
    public void Given_CohortBelowThreshold_When_Calculating_Then_HidesAllCountsAndSkills()
    {
        // Arrange
        var current = Snapshot(40, 9, Row("docker", 30, 9));
        var previous = Snapshot(40, 20, Row("docker", 30, 15));

        // Act
        var report = _calculator.Calculate(current, previous, DefaultSettings);

        // Assert
        report.Should().BeEquivalentTo(SkillGapInsightsReport.InsufficientData());
        report.EligibleEvaluations.Should().BeNull();
        report.DistinctContributors.Should().BeNull();
        report.Skills.Should().BeEmpty();
    }

    [Fact]
    public void Given_SnapshotWithMoreContributorsThanEvaluations_When_Calculating_Then_TreatsItAsInsufficientData()
    {
        // Arrange
        var current = Snapshot(5, 12, Row("docker", 5, 5));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Availability.Should().Be(InsightsAvailability.InsufficientData);
    }

    [Fact]
    public void Given_SkillBelowThreshold_When_Calculating_Then_HidesSkillAndCountsItAsSuppressed()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 15, 12), Row("rust", 9, 9));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Skills.Select(skill => skill.Skill).Should().Equal("docker");
        report.SuppressedSkillCount.Should().Be(1);
    }

    public static TheoryData<AiSkillAggregateRow> InvalidRows => new()
    {
        Row(" ", 12, 10),
        Row("zero-count", 0, 0),
        Row("no-contributors", 12, 0),
        Row("more-contributors-than-count", 10, 11),
        Row("more-than-eligible", 25, 10),
        Row("more-than-cohort", 13, 13)
    };

    [Theory]
    [MemberData(nameof(InvalidRows))]
    public void Given_InvalidSourceRow_When_Calculating_Then_IgnoresRowWithoutCountingItAsSuppressed(
        AiSkillAggregateRow invalidRow)
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 12, 10), invalidRow);

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Skills.Select(skill => skill.Skill).Should().Equal("docker");
        report.SuppressedSkillCount.Should().Be(0);
    }

    [Fact]
    public void Given_SkillReportedTwiceBySource_When_Calculating_Then_IgnoresBothRows()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 12, 10), Row("docker", 11, 10), Row("sql", 10, 10));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Skills.Select(skill => skill.Skill).Should().Equal("sql");
    }

    [Fact]
    public void Given_SkillsWithEqualRateAndCount_When_Calculating_Then_OrdersThemByNameOrdinally()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("sql", 10, 10), Row("css", 10, 10), Row("docker", 14, 11));

        // Act
        var report = _calculator.Calculate(current, null, DefaultSettings);

        // Assert
        report.Skills.Select(skill => skill.Skill).Should().Equal("docker", "css", "sql");
    }

    [Fact]
    public void Given_MoreVisibleSkillsThanMaximum_When_Calculating_Then_KeepsOnlyTopSkills()
    {
        // Arrange
        var settings = DefaultSettings with { MaximumSkills = 1 };
        var current = Snapshot(20, 12, Row("sql", 10, 10), Row("docker", 14, 11));

        // Act
        var report = _calculator.Calculate(current, null, settings);

        // Assert
        report.Skills.Select(skill => skill.Skill).Should().Equal("docker");
    }

    [Theory]
    [InlineData(10, 0.5, 0.0909, SkillGapTrend.Rising)]
    [InlineData(11, 0.5455, 0.0454, SkillGapTrend.Stable)]
    [InlineData(12, 0.5909, 0.0, SkillGapTrend.Stable)]
    [InlineData(15, 0.7273, -0.1364, SkillGapTrend.Falling)]
    public void Given_ComparablePreviousPeriod_When_Calculating_Then_ReportsRateChangeAndTrend(
        int previousMissingCount,
        double expectedPreviousRate,
        double expectedRateChange,
        SkillGapTrend expectedTrend)
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 12, 10));
        var previous = Snapshot(20, 12, Row("docker", previousMissingCount, 10));

        // Act
        var report = _calculator.Calculate(current, previous, DefaultSettings);

        // Assert
        report.PreviousPeriodAvailability.Should().Be(InsightsAvailability.Available);
        report.Skills.Should().ContainSingle();
        report.Skills[0].PreviousSmoothedRate.Should().Be(expectedPreviousRate);
        report.Skills[0].RateChange.Should().Be(expectedRateChange);
        report.Skills[0].Trend.Should().Be(expectedTrend);
    }

    [Fact]
    public void Given_PreviousPeriodBelowThreshold_When_Calculating_Then_MarksEveryTrendAsNotComparable()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 12, 10));
        var previous = Snapshot(30, 9, Row("docker", 5, 5));

        // Act
        var report = _calculator.Calculate(current, previous, DefaultSettings);

        // Assert
        report.PreviousPeriodAvailability.Should().Be(InsightsAvailability.InsufficientData);
        report.Skills[0].PreviousSmoothedRate.Should().BeNull();
        report.Skills[0].RateChange.Should().BeNull();
        report.Skills[0].Trend.Should().Be(SkillGapTrend.NotComparable);
    }

    [Fact]
    public void Given_SkillBelowThresholdInPreviousPeriod_When_Calculating_Then_DoesNotExposePreviousRate()
    {
        // Arrange
        var current = Snapshot(20, 12, Row("docker", 12, 10), Row("sql", 10, 10));
        var previous = Snapshot(20, 12, Row("docker", 9, 9), Row("sql", 10, 10));

        // Act
        var report = _calculator.Calculate(current, previous, DefaultSettings);

        // Assert
        report.Skills.Should().Equal(
            new SkillGapInsight("docker", 12, 10, 0.6, 0.5909, null, null, SkillGapTrend.NotComparable),
            new SkillGapInsight("sql", 10, 10, 0.5, 0.5, 0.5, 0.0, SkillGapTrend.Stable));
    }

    [Fact]
    public void Given_SameRowsInDifferentOrder_When_Calculating_Then_ReturnsIdenticalReports()
    {
        // Arrange
        var rows = new[] { Row("sql", 10, 10), Row("docker", 14, 11), Row("css", 10, 10), Row("rust", 3, 3) };
        var current = Snapshot(20, 12, rows);
        var reversed = Snapshot(20, 12, Enumerable.Reverse(rows).ToArray());

        // Act
        var firstReport = _calculator.Calculate(current, null, DefaultSettings);
        var secondReport = _calculator.Calculate(reversed, null, DefaultSettings);

        // Assert
        secondReport.Should().BeEquivalentTo(firstReport, options => options.WithStrictOrdering());
    }

    [Theory]
    [InlineData(typeof(SkillGapInsightsReport))]
    [InlineData(typeof(SkillGapInsight))]
    [InlineData(typeof(AiAggregateSnapshot))]
    [InlineData(typeof(AiSkillAggregateRow))]
    public void Given_PublicAggregateType_When_InspectingProperties_Then_ContainsNoPersonalIdentifiers(
        Type aggregateType)
    {
        // Arrange
        var forbiddenNames = new[] { "StudentId", "OfferId", "CvFingerprint", "Fingerprint", "Cv", "Evidence", "Prompt" };

        // Act
        var propertyNames = aggregateType.GetProperties().Select(property => property.Name).ToArray();

        // Assert
        propertyNames.Should().NotContain(forbiddenNames);
    }
}
