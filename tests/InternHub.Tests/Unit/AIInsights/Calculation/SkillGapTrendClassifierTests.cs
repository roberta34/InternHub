using FluentAssertions;
using InternHub.Api.Features.AIInsights.Calculation;

namespace InternHub.Tests.Unit.AIInsights.Calculation;

public sealed class SkillGapTrendClassifierTests
{
    [Theory]
    [InlineData(0.05, 0.05, SkillGapTrend.Rising)]
    [InlineData(0.2, 0.05, SkillGapTrend.Rising)]
    [InlineData(0.0499, 0.05, SkillGapTrend.Stable)]
    [InlineData(0.0, 0.05, SkillGapTrend.Stable)]
    [InlineData(-0.0499, 0.05, SkillGapTrend.Stable)]
    [InlineData(-0.05, 0.05, SkillGapTrend.Falling)]
    [InlineData(-0.3, 0.05, SkillGapTrend.Falling)]
    [InlineData(0.0, 0.0, SkillGapTrend.Stable)]
    [InlineData(0.0001, 0.0, SkillGapTrend.Rising)]
    [InlineData(-0.0001, 0.0, SkillGapTrend.Falling)]
    [InlineData(null, 0.05, SkillGapTrend.NotComparable)]
    public void Given_RateChangeAndTolerance_When_Classifying_Then_ReturnsExpectedTrend(
        double? rateChange,
        double tolerance,
        SkillGapTrend expectedTrend)
    {
        // Arrange

        // Act
        var trend = SkillGapTrendClassifier.Classify(rateChange, tolerance);

        // Assert
        trend.Should().Be(expectedTrend);
    }
}
