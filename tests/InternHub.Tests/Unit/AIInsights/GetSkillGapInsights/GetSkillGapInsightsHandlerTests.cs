using System.Security.Claims;
using FluentAssertions;
using InternHub.Api.Features.AIInsights;
using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Api.Features.InternshipCandidacies.RecruiterAccess;
using InternHub.Api.Features.Shared;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.Extensions.Options;
using static InternHub.Tests.Unit.AIInsights.Calculation.SkillGapSnapshotFactory;

namespace InternHub.Tests.Unit.AIInsights.GetSkillGapInsights;

public sealed class GetSkillGapInsightsHandlerTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 1, 15, 30, 0, TimeSpan.Zero);
    private static readonly DateTime CurrentFromUtc = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CurrentToUtc = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PreviousFromUtc = new(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_UnauthenticatedCaller_When_Handling_Then_ReturnsUnauthorizedWithoutReadingSource()
    {
        // Arrange
        var guard = FakeRecruiterAccessGuard.Unauthorized();
        var source = new FakeAiInsightsSource();
        var handler = CreateHandler(guard, source);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, "bad-date", null));

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        guard.CallCount.Should().Be(1);
        source.LoadCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentCaller_When_Handling_Then_ReturnsForbiddenWithoutReadingSource()
    {
        // Arrange
        var guard = FakeRecruiterAccessGuard.Forbidden();
        var source = new FakeAiInsightsSource();
        var handler = CreateHandler(guard, source);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Student")], "Test"));

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(user, null, null));

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        guard.LastUser.Should().BeSameAs(user);
        source.LoadCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("2026-11-01T10:00:00Z", null)]
    [InlineData("2026-11-20", "2026-11-10")]
    [InlineData(null, "2026-12-02")]
    public async Task Given_InvalidPeriod_When_Handling_Then_ReturnsValidationWithoutReadingSource(
        string? fromDate,
        string? toDate)
    {
        // Arrange
        var source = new FakeAiInsightsSource();
        var handler = CreateHandler(FakeRecruiterAccessGuard.Authorized(), source);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, fromDate, toDate));

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        source.LoadCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_NoDatesAndSufficientCohort_When_Handling_Then_LoadsLastThirtyCompleteDaysAndPreviousPeriod()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(20, 12, Row("docker", 12, 10)));
        var timeProvider = new FixedTimeProvider(NowUtc);
        var handler = CreateHandler(FakeRecruiterAccessGuard.Authorized(), source, timeProvider: timeProvider);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, null, null));

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        source.RequestedPeriods.Should().Equal((CurrentFromUtc, CurrentToUtc), (PreviousFromUtc, CurrentFromUtc));
        result.Value!.FromUtc.Should().Be(CurrentFromUtc);
        result.Value.ToUtc.Should().Be(CurrentToUtc);
        result.Value.PreviousFromUtc.Should().Be(PreviousFromUtc);
        result.Value.PreviousToUtc.Should().Be(CurrentFromUtc);
        timeProvider.UtcNowCalls.Should().Be(1);
    }

    [Fact]
    public async Task Given_CurrentCohortBelowThreshold_When_Handling_Then_ReturnsInsufficientDataWithoutLoadingPreviousPeriod()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(30, 9, Row("docker", 20, 9)))
            .WithSnapshot(PreviousFromUtc, Snapshot(40, 20, Row("docker", 20, 15)));
        var handler = CreateHandler(FakeRecruiterAccessGuard.Authorized(), source);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, null, null));

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value!.Status.Should().Be("InsufficientData");
        result.Value.EligibleEvaluations.Should().BeNull();
        result.Value.DistinctContributors.Should().BeNull();
        result.Value.PreviousPeriodStatus.Should().BeNull();
        result.Value.Skills.Should().BeEmpty();
        result.Value.MinimumCohortSize.Should().Be(10);
        source.LoadCalls.Should().Be(1);
    }

    [Fact]
    public async Task Given_BothPeriodsSufficient_When_Handling_Then_MapsReportToResponseWithStringStatuses()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(20, 12, Row("docker", 12, 10), Row("rust", 4, 4)))
            .WithSnapshot(PreviousFromUtc, Snapshot(20, 12, Row("docker", 10, 10)));
        var handler = CreateHandler(FakeRecruiterAccessGuard.Authorized(), source);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, null, null));

        // Assert
        result.Value!.Status.Should().Be("Available");
        result.Value.PreviousPeriodStatus.Should().Be("Available");
        result.Value.EligibleEvaluations.Should().Be(20);
        result.Value.DistinctContributors.Should().Be(12);
        result.Value.SuppressedSkillCount.Should().Be(1);
        result.Value.Skills.Should().Equal(
            new SkillGapInsightResponse("docker", 12, 10, 0.6, 0.5909, 0.5, 0.0909, "Rising"));
    }

    [Fact]
    public async Task Given_ConfiguredLowerCohortSize_When_Handling_Then_UsesConfiguredThreshold()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(8, 6, Row("docker", 6, 5)));
        var options = new AiInsightsOptions { MinimumCohortSize = 5 };
        var handler = CreateHandler(FakeRecruiterAccessGuard.Authorized(), source, options);

        // Act
        var result = await handler.HandleAsync(new GetSkillGapInsightsQuery(null, null, null));

        // Assert
        result.Value!.Status.Should().Be("Available");
        result.Value.MinimumCohortSize.Should().Be(5);
        result.Value.Skills.Select(skill => skill.Skill).Should().Equal("docker");
    }

    [Theory]
    [InlineData(typeof(GetSkillGapInsightsResponse))]
    [InlineData(typeof(SkillGapInsightResponse))]
    public void Given_ResponseType_When_InspectingProperties_Then_ContainsNoPersonalIdentifiers(Type responseType)
    {
        // Arrange
        var forbiddenNames = new[] { "StudentId", "OfferId", "RecruiterId", "CvFingerprint", "KeyVersion", "ConsentVersion", "Provider", "PromptVersion" };

        // Act
        var propertyNames = responseType.GetProperties().Select(property => property.Name).ToArray();

        // Assert
        propertyNames.Should().NotContain(forbiddenNames);
    }

    private static GetSkillGapInsightsHandler CreateHandler(
        IRecruiterAccessGuard guard,
        FakeAiInsightsSource source,
        AiInsightsOptions? options = null,
        TimeProvider? timeProvider = null) =>
        new(
            guard,
            source,
            new SkillGapInsightsCalculator(),
            Options.Create(options ?? new AiInsightsOptions()),
            timeProvider ?? new FixedTimeProvider(NowUtc));
}
