using FluentAssertions;
using InternHub.Api.Features.AIInsights.Calculation;

namespace InternHub.Tests.Unit.AIInsights.Calculation;

public sealed class ReportingPeriodTests
{
    [Fact]
    public void Given_ThirtyDayPeriod_When_GettingPreviousPeriod_Then_ReturnsAdjacentPeriodOfSameLength()
    {
        // Arrange
        var period = new ReportingPeriod(
            new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        // Act
        var previous = period.Previous();

        // Assert
        previous.FromUtc.Should().Be(new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc));
        previous.ToUtc.Should().Be(period.FromUtc);
        previous.Length.Should().Be(TimeSpan.FromDays(30));
        previous.FromUtc.Kind.Should().Be(DateTimeKind.Utc);
    }
}
