using FluentAssertions;
using InternHub.Api.Features.AIInsights;
using InternHub.Api.Features.AIInsights.Calculation;

namespace InternHub.Tests.Unit.AIInsights;

public sealed class AiInsightsOptionsTests
{
    [Fact]
    public void Given_DefaultOptions_When_Validating_Then_AreValidAndMapToSettings()
    {
        // Arrange
        var options = new AiInsightsOptions();

        // Act
        var isValid = options.IsValid();
        var settings = options.ToSettings();

        // Assert
        isValid.Should().BeTrue();
        options.DefaultPeriodDays.Should().Be(30);
        options.MaximumPeriodDays.Should().Be(366);
        settings.Should().Be(new SkillGapInsightsSettings(10, 1.0, 0.05, 50));
    }

    public static TheoryData<AiInsightsOptions> InvalidOptions => new()
    {
        new AiInsightsOptions { MinimumCohortSize = 4 },
        new AiInsightsOptions { MinimumCohortSize = 1001 },
        new AiInsightsOptions { SmoothingAlpha = -0.1 },
        new AiInsightsOptions { SmoothingAlpha = 10.5 },
        new AiInsightsOptions { SmoothingAlpha = double.NaN },
        new AiInsightsOptions { DefaultPeriodDays = 0 },
        new AiInsightsOptions { DefaultPeriodDays = 40, MaximumPeriodDays = 31 },
        new AiInsightsOptions { MaximumPeriodDays = 367 },
        new AiInsightsOptions { TrendTolerance = -0.01 },
        new AiInsightsOptions { TrendTolerance = 1.5 },
        new AiInsightsOptions { MaximumSkills = 0 },
        new AiInsightsOptions { MaximumSkills = 201 }
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public void Given_ValueOutsideAllowedRange_When_Validating_Then_IsInvalid(AiInsightsOptions options)
    {
        // Arrange

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(5, 0.0, 1, 0.0, 1)]
    [InlineData(1000, 10.0, 366, 1.0, 200)]
    public void Given_BoundaryValues_When_Validating_Then_IsValid(
        int minimumCohortSize,
        double smoothingAlpha,
        int defaultPeriodDays,
        double trendTolerance,
        int maximumSkills)
    {
        // Arrange
        var options = new AiInsightsOptions
        {
            MinimumCohortSize = minimumCohortSize,
            SmoothingAlpha = smoothingAlpha,
            DefaultPeriodDays = defaultPeriodDays,
            TrendTolerance = trendTolerance,
            MaximumSkills = maximumSkills
        };

        // Act
        var isValid = options.IsValid();

        // Assert
        isValid.Should().BeTrue();
    }
}
