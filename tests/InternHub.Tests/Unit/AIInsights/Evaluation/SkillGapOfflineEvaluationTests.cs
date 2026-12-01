using FluentAssertions;
using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.Sources;
using static InternHub.Tests.Unit.AIInsights.Evaluation.SyntheticSkillGapDataset;

namespace InternHub.Tests.Unit.AIInsights.Evaluation;

/// <summary>
/// Evaluare offline (S6.12): pipeline-ul complet pe date sintetice, comparat cu statisticile calculate de mana.
/// Rezultatele descriu iesirea modelului AI, nu adevarul despre studenti.
/// </summary>
public sealed class SkillGapOfflineEvaluationTests
{
    private const double RoundingTolerance = 0.0001;

    private static readonly SkillGapInsightsReport ExpectedMainReport = new(
        InsightsAvailability.Available,
        InsightsAvailability.Available,
        EligibleEvaluations: 25,
        DistinctContributors: 20,
        SuppressedSkillCount: 1,
        Skills:
        [
            new SkillGapInsight("sql", 15, 15, 0.6, 0.5926, 0.7727, -0.1801, SkillGapTrend.Falling),
            new SkillGapInsight("docker", 14, 14, 0.56, 0.5556, 0.5, 0.0556, SkillGapTrend.Rising)
        ]);

    [Fact]
    public void Given_MainScenario_When_AggregatingCurrentPeriod_Then_IgnoresDuplicatesExpiredOutOfPeriodAndInvalidSkills()
    {
        // Arrange
        var observations = MainScenario();

        // Act
        var snapshot = OfflineSkillGapPipeline.Aggregate(observations, CurrentPeriod, NowUtc);

        // Assert
        snapshot.EligibleEvaluations.Should().Be(25);
        snapshot.DistinctContributors.Should().Be(20);
        snapshot.Skills.Should().Equal(
            new AiSkillAggregateRow("docker", 14, 14),
            new AiSkillAggregateRow("kubernetes", 4, 4),
            new AiSkillAggregateRow("sql", 15, 15));
    }

    [Fact]
    public void Given_MainScenario_When_RunningPipeline_Then_MatchesHandComputedStatistics()
    {
        // Arrange
        var observations = MainScenario();

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        report.Should().BeEquivalentTo(ExpectedMainReport, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Given_SameScenario_When_RunningTwice_Then_ResultsAreIdentical()
    {
        // Arrange
        var observations = MainScenario();

        // Act
        var firstReport = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);
        var secondReport = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        secondReport.Should().BeEquivalentTo(firstReport, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Given_ReversedInputOrder_When_RunningPipeline_Then_ResultDoesNotDependOnOrder()
    {
        // Arrange
        var observations = Enumerable.Reverse(MainScenario()).ToArray();

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        report.Should().BeEquivalentTo(ExpectedMainReport, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Given_OlderDuplicateEvaluations_When_RunningPipeline_Then_ResultIsUnchanged()
    {
        // Arrange
        var observations = MainScenarioWithOlderDuplicates();

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        report.Should().BeEquivalentTo(ExpectedMainReport, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Given_CohortBelowThreshold_When_RunningPipeline_Then_ReturnsInsufficientDataInsteadOfEstimates()
    {
        // Arrange
        var observations = InsufficientCohortScenario();

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        report.Should().BeEquivalentTo(SkillGapInsightsReport.InsufficientData());
    }

    [Theory]
    [InlineData(9, false, 1)]
    [InlineData(10, true, 0)]
    [InlineData(11, true, 0)]
    public void Given_RareSkillAroundThreshold_When_RunningPipeline_Then_ShowsItOnlyFromThreshold(
        int studentsMissingRareSkill,
        bool expectedVisible,
        int expectedSuppressedSkills)
    {
        // Arrange
        var observations = RareSkillScenario(studentsMissingRareSkill);

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);

        // Assert
        report.Skills.Any(skill => skill.Skill == "rare").Should().Be(expectedVisible);
        report.SuppressedSkillCount.Should().Be(expectedSuppressedSkills);
    }

    // cohortele au cel putin 10 contributori la skill; sub prag skillul e ascuns, deci nu ar fi nimic de masurat
    [Theory]
    [InlineData(20, 10)]
    [InlineData(30, 12)]
    [InlineData(50, 10)]
    [InlineData(100, 20)]
    [InlineData(100, 80)]
    [InlineData(40, 20)]
    public void Given_KnownProportion_When_RunningPipeline_Then_SmoothedRateStaysWithinSmoothingBias(
        int studentCount,
        int missingCount)
    {
        // Arrange
        var observations = KnownProportionScenario(studentCount, missingCount);
        var trueProportion = (double)missingCount / studentCount;
        var alpha = Settings.SmoothingAlpha;
        var maximumBias = alpha * Math.Abs(1 - (2 * trueProportion)) / (studentCount + (2 * alpha));

        // Act
        var report = OfflineSkillGapPipeline.Run(observations, CurrentPeriod, NowUtc, Settings);
        var docker = report.Skills.Single(skill => skill.Skill == "docker");

        // Assert
        docker.Frequency.Should().BeApproximately(trueProportion, RoundingTolerance);
        Math.Abs(docker.SmoothedRate - trueProportion).Should().BeLessThanOrEqualTo(maximumBias + RoundingTolerance);
        docker.SmoothedRate.Should().BeInRange(
            Math.Min(trueProportion, 0.5) - RoundingTolerance,
            Math.Max(trueProportion, 0.5) + RoundingTolerance);
    }

    [Fact]
    public void Given_GrowingCohortsWithSameProportion_When_RunningPipeline_Then_EstimationErrorShrinks()
    {
        // Arrange
        var cohortSizes = new[] { 50, 100, 1000 };

        // Act
        var errors = cohortSizes
            .Select(size => OfflineSkillGapPipeline.Run(KnownProportionScenario(size, size / 5), CurrentPeriod, NowUtc, Settings))
            .Select(report => Math.Abs(report.Skills.Single(skill => skill.Skill == "docker").SmoothedRate - 0.2))
            .ToArray();

        // Assert
        errors.Should().BeInDescendingOrder();
        errors[^1].Should().BeLessThan(0.001);
    }
}
