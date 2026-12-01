using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using static InternHub.Tests.Unit.AIInsights.Calculation.SkillGapSnapshotFactory;

namespace InternHub.Tests.Integration.AIInsights;

[Collection("Integration")]
public sealed class GetSkillGapInsightsEndpointTests
{
    private const string Route = "/api/v1/ai/insights/skill-gaps";
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTime CurrentFromUtc = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PreviousFromUtc = new(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_AnonymousCaller_When_GettingSkillGaps_Then_ReturnsUnauthorizedWithoutReadingSource()
    {
        // Arrange
        var source = new FakeAiInsightsSource();
        await using var host = await StartWithSource(null, source);

        // Act
        using var response = await host.Client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        source.LoadCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentCaller_When_GettingSkillGaps_Then_ReturnsForbiddenWithoutReadingSource()
    {
        // Arrange
        var source = new FakeAiInsightsSource();
        await using var host = await StartWithSource(AiInsightsTestHost.Student(), source);

        // Act
        using var response = await host.Client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        source.LoadCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_RecruiterAndSufficientData_When_GettingSkillGaps_Then_ReturnsAggregatedInsights()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(20, 12, Row("docker", 12, 10), Row("rust", 3, 3)))
            .WithSnapshot(PreviousFromUtc, Snapshot(20, 12, Row("docker", 10, 10)));
        await using var host = await StartWithSource(AiInsightsTestHost.Recruiter(), source);

        // Act
        using var response = await host.Client.GetAsync(Route);
        var body = await response.Content.ReadFromJsonAsync<GetSkillGapInsightsResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body!.Status.Should().Be("Available");
        body.FromUtc.Should().Be(CurrentFromUtc);
        body.EligibleEvaluations.Should().Be(20);
        body.DistinctContributors.Should().Be(12);
        body.SuppressedSkillCount.Should().Be(1);
        body.Skills.Should().Equal(
            new SkillGapInsightResponse("docker", 12, 10, 0.6, 0.5909, 0.5, 0.0909, "Rising"));
        source.LoadCalls.Should().Be(2);
    }

    [Fact]
    public async Task Given_RecruiterWithBearerStyleRoleClaim_When_GettingSkillGaps_Then_IsAuthorized()
    {
        // Arrange
        await using var host = await StartWithSource(
            AiInsightsTestHost.RecruiterWithRoleClaim(),
            new FakeAiInsightsSource());

        // Act
        using var response = await host.Client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Given_FewerContributorsThanThreshold_When_GettingSkillGaps_Then_ReturnsInsufficientDataWithoutCounts()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(14, 9, Row("docker", 9, 9)));
        await using var host = await StartWithSource(AiInsightsTestHost.Recruiter(), source);

        // Act
        using var response = await host.Client.GetAsync(Route);
        var json = await response.Content.ReadAsStringAsync();
        var body = await response.Content.ReadFromJsonAsync<GetSkillGapInsightsResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body!.Status.Should().Be("InsufficientData");
        body.EligibleEvaluations.Should().BeNull();
        body.DistinctContributors.Should().BeNull();
        body.Skills.Should().BeEmpty();
        json.Should().NotContain("docker");
        source.LoadCalls.Should().Be(1);
    }

    [Theory]
    [InlineData("?fromDate=2026-11-20&toDate=2026-11-10")]
    [InlineData("?toDate=2026-12-02")]
    [InlineData("?fromDate=2026-11-01T00:00:00Z")]
    [InlineData("?fromDate=2025-01-01&toDate=2026-12-01")]
    public async Task Given_InvalidPeriod_When_GettingSkillGaps_Then_ReturnsBadRequestWithoutReadingSource(
        string queryString)
    {
        // Arrange
        var source = new FakeAiInsightsSource();
        await using var host = await StartWithSource(AiInsightsTestHost.Recruiter(), source);

        // Act
        using var response = await host.Client.GetAsync(Route + queryString);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        source.LoadCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_ExplicitPeriod_When_GettingSkillGaps_Then_AsksSourceForWholeUtcDays()
    {
        // Arrange
        var source = new FakeAiInsightsSource();
        await using var host = await StartWithSource(AiInsightsTestHost.Recruiter(), source);

        // Act
        using var response = await host.Client.GetAsync(Route + "?fromDate=2026-11-10&toDate=2026-11-20");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        source.RequestedPeriods.Should().Equal(
            (new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task Given_ConfiguredCohortSize_When_GettingSkillGaps_Then_UsesConfiguredThreshold()
    {
        // Arrange
        var source = new FakeAiInsightsSource()
            .WithSnapshot(CurrentFromUtc, Snapshot(8, 6, Row("docker", 6, 5)));
        await using var host = await AiInsightsTestHost.StartAsync(
            AiInsightsTestHost.Recruiter(),
            NowUtc,
            services => ReplaceSource(services, source),
            new Dictionary<string, string?> { ["AIInsights:MinimumCohortSize"] = "5" });

        // Act
        var body = await host.Client.GetFromJsonAsync<GetSkillGapInsightsResponse>(Route);

        // Assert
        body!.Status.Should().Be("Available");
        body.MinimumCohortSize.Should().Be(5);
    }

    [Fact]
    public async Task Given_CohortSizeBelowAllowedMinimum_When_StartingHost_Then_FailsOptionsValidation()
    {
        // Arrange
        var configuration = new Dictionary<string, string?> { ["AIInsights:MinimumCohortSize"] = "1" };

        // Act
        var start = () => AiInsightsTestHost.StartAsync(
            AiInsightsTestHost.Recruiter(),
            NowUtc,
            services => ReplaceSource(services, new FakeAiInsightsSource()),
            configuration);

        // Assert
        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    private static Task<AiInsightsTestHost> StartWithSource(
        IReadOnlyList<System.Security.Claims.Claim>? claims,
        FakeAiInsightsSource source) =>
        AiInsightsTestHost.StartAsync(claims, NowUtc, services => ReplaceSource(services, source));

    private static void ReplaceSource(IServiceCollection services, IAiInsightsSource source)
    {
        services.RemoveAll<IAiInsightsSource>();
        services.AddSingleton(source);
    }
}
