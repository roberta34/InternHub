using System.Globalization;
using FluentAssertions;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Api.Features.Shared;

namespace InternHub.Tests.Unit.AIInsights.GetSkillGapInsights;

public sealed class ReportingPeriodResolverTests
{
    private static readonly DateOnly TodayUtc = new(2026, 12, 1);
    private const int DefaultPeriodDays = 30;
    private const int MaximumPeriodDays = 366;

    [Theory]
    [InlineData(null, null, "2026-11-01", "2026-12-01")]
    [InlineData("", " ", "2026-11-01", "2026-12-01")]
    [InlineData("2026-11-10", null, "2026-11-10", "2026-12-01")]
    [InlineData(null, "2026-11-15", "2026-10-16", "2026-11-15")]
    [InlineData("2026-01-01", "2026-02-01", "2026-01-01", "2026-02-01")]
    [InlineData("2025-12-01", "2026-12-01", "2025-12-01", "2026-12-01")]
    [InlineData("2026-11-30", "2026-12-01", "2026-11-30", "2026-12-01")]
    public void Given_ValidDates_When_Resolving_Then_ReturnsWholeUtcDayPeriod(
        string? fromDate,
        string? toDate,
        string expectedFrom,
        string expectedTo)
    {
        // Arrange

        // Act
        var result = ReportingPeriodResolver.Resolve(fromDate, toDate, TodayUtc, DefaultPeriodDays, MaximumPeriodDays);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value!.FromUtc.Should().Be(StartOfDayUtc(expectedFrom));
        result.Value.ToUtc.Should().Be(StartOfDayUtc(expectedTo));
        result.Value.FromUtc.Kind.Should().Be(DateTimeKind.Utc);
        result.Value.ToUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Theory]
    [InlineData("2026/11/01", null)]
    [InlineData("not-a-date", null)]
    [InlineData("2026-11-01T00:00:00Z", null)]
    [InlineData(null, "2026-13-01")]
    [InlineData("2026-11-10", "2026-11-10")]
    [InlineData("2026-11-20", "2026-11-10")]
    [InlineData("2026-12-02", null)]
    [InlineData(null, "2026-12-02")]
    [InlineData("2025-01-01", "2026-12-01")]
    [InlineData("0001-01-01", "0001-01-10")]
    [InlineData(null, "0001-01-05")]
    public void Given_InvalidDates_When_Resolving_Then_ReturnsValidation(
        string? fromDate,
        string? toDate)
    {
        // Arrange

        // Act
        var result = ReportingPeriodResolver.Resolve(fromDate, toDate, TodayUtc, DefaultPeriodDays, MaximumPeriodDays);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().NotBeNullOrWhiteSpace();
        result.Value.Should().BeNull();
    }

    private static DateTime StartOfDayUtc(string date) =>
        DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture)
            .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
