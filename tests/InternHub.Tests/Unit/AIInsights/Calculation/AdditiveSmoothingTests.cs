using FluentAssertions;
using InternHub.Api.Features.AIInsights.Calculation;

namespace InternHub.Tests.Unit.AIInsights.Calculation;

public sealed class AdditiveSmoothingTests
{
    [Theory]
    [InlineData(12, 20, 1.0, 13.0 / 22.0)]
    [InlineData(10, 10, 1.0, 11.0 / 12.0)]
    [InlineData(0, 10, 1.0, 1.0 / 12.0)]
    [InlineData(5, 10, 0.0, 0.5)]
    [InlineData(3, 10, 2.0, 5.0 / 14.0)]
    public void Given_CountsAndAlpha_When_CalculatingRate_Then_ReturnsLaplaceEstimate(
        int missingCount,
        int totalCount,
        double alpha,
        double expectedRate)
    {
        // Arrange

        // Act
        var rate = AdditiveSmoothing.Rate(missingCount, totalCount, alpha);

        // Assert
        rate.Should().BeApproximately(expectedRate, 1e-12);
    }

    [Fact]
    public void Given_NoEvaluationsAndNoSmoothing_When_CalculatingRate_Then_ReturnsZeroInsteadOfDividingByZero()
    {
        // Arrange
        const int missingCount = 0;
        const int totalCount = 0;
        const double alpha = 0.0;

        // Act
        var rate = AdditiveSmoothing.Rate(missingCount, totalCount, alpha);

        // Assert
        rate.Should().Be(0);
    }
}
