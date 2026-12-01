using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using static InternHub.Tests.Integration.AIInsights.SyntheticHistory;

namespace InternHub.Tests.Integration.AIInsights;

// endpointul cap-coada peste istoricul real din SQLite, prin adaptorul EF
[Collection("Integration")]
public sealed class GetSkillGapInsightsHistoryEndpointTests
{
    private const string Route = "/api/v1/ai/insights/skill-gaps";
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTime CurrentPeriodDay = new(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PreviousPeriodDay = new(2026, 10, 20, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_TwelveStudentsWithHistory_When_RecruiterGetsSkillGaps_Then_ReturnsAggregatesFromHistory()
    {
        // Arrange
        await using var host = await AiInsightsTestHost.StartAsync(AiInsightsTestHost.Recruiter(), NowUtc);
        await host.SeedHistoryAsync(OnePerStudent(1, 12, CurrentPeriodDay, "Docker"));
        await host.SeedHistoryAsync(OnePerStudent(1, 10, PreviousPeriodDay.AddDays(-1), "Docker"));
        await host.SeedHistoryAsync(OnePerStudentOnOffer(2, 1, 3, CurrentPeriodDay, "Rust"));

        // Act
        var body = await host.Client.GetFromJsonAsync<GetSkillGapInsightsResponse>(Route);

        // Assert
        body!.Status.Should().Be("Available");
        body.EligibleEvaluations.Should().Be(15);
        body.DistinctContributors.Should().Be(12);
        body.SuppressedSkillCount.Should().Be(1);
        body.PreviousPeriodStatus.Should().Be("Available");
        body.Skills.Should().Equal(
            new SkillGapInsightResponse("docker", 12, 12, 0.8, 0.7647, 0.9167, -0.152, "Falling"));
    }

    [Fact]
    public async Task Given_NineStudentsWithHistory_When_RecruiterGetsSkillGaps_Then_ReturnsInsufficientData()
    {
        // Arrange
        await using var host = await AiInsightsTestHost.StartAsync(AiInsightsTestHost.Recruiter(), NowUtc);
        await host.SeedHistoryAsync(OnePerStudent(1, 9, CurrentPeriodDay, "docker"));

        // Act
        using var response = await host.Client.GetAsync(Route);
        var json = await response.Content.ReadAsStringAsync();
        var body = await response.Content.ReadFromJsonAsync<GetSkillGapInsightsResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body!.Status.Should().Be("InsufficientData");
        body.EligibleEvaluations.Should().BeNull();
        json.Should().NotContain("docker");
    }

    [Fact]
    public async Task Given_DuplicatesAndExpiredRows_When_RecruiterGetsSkillGaps_Then_TheyDoNotReachTheThreshold()
    {
        // Arrange
        await using var host = await AiInsightsTestHost.StartAsync(AiInsightsTestHost.Recruiter(), NowUtc);
        await host.SeedHistoryAsync(OnePerStudent(1, 9, CurrentPeriodDay, "docker"));
        await host.SeedHistoryAsync([Evaluation(1, 1, CurrentPeriodDay.AddHours(1), "docker")]);
        await host.SeedHistoryAsync([Evaluation(10, 1, CurrentPeriodDay, NowUtc.UtcDateTime, "docker")]);

        // Act
        var body = await host.Client.GetFromJsonAsync<GetSkillGapInsightsResponse>(Route);

        // Assert
        body!.Status.Should().Be("InsufficientData");
    }

    [Fact]
    public async Task Given_StoredHistory_When_RecruiterGetsSkillGaps_Then_ResponseBodyContainsNoPersonalOrProvenanceData()
    {
        // Arrange
        await using var host = await AiInsightsTestHost.StartAsync(AiInsightsTestHost.Recruiter(), NowUtc);
        await host.SeedHistoryAsync(OnePerStudent(1, 12, CurrentPeriodDay, "docker"));

        // Act
        using var response = await host.Client.GetAsync(Route);
        var json = await response.Content.ReadAsStringAsync();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        json.Should().Contain("docker");
        json.Should().NotContainAny(
            StudentId(1).ToString(),
            OfferId(1).ToString(),
            Fingerprint,
            Provider,
            PromptVersion,
            ConsentVersion,
            "synthetic matched skill",
            "studentId",
            "offerId",
            "fingerprint");
    }
}
