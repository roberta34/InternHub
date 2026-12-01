using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Unit.AIInsights.Fakes;

namespace InternHub.Tests.Integration.AIInsights;

// verifica doar ca Program.cs descopera modulul; restul comportamentului e testat pe host-ul minimal
[Collection("Integration")]
public sealed class AiInsightsProductionHostSmokeTests
{
    private const string Route = "/api/v1/ai/insights/skill-gaps";
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Given_RecruiterAndNoHistory_When_CallingProductionHost_Then_ReturnsInsufficientData()
    {
        // Arrange
        using var factory = new InternHubSqliteFactory(timeProvider: new FixedTimeProvider(NowUtc));
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(Route);
        var body = await response.Content.ReadFromJsonAsync<GetSkillGapInsightsResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body!.Status.Should().Be("InsufficientData");
        body.Skills.Should().BeEmpty();
    }

    [Fact]
    public async Task Given_AnonymousCaller_When_CallingProductionHost_Then_ReturnsUnauthorized()
    {
        // Arrange
        using var factory = new InternHubSqliteFactory(
            timeProvider: new FixedTimeProvider(NowUtc),
            authenticateRecruiter: false);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Given_StudentCaller_When_CallingProductionHost_Then_ReturnsForbidden()
    {
        // Arrange
        using var factory = new InternHubSqliteFactory(
            timeProvider: new FixedTimeProvider(NowUtc),
            studentId: Guid.Parse("dddddddd-0000-0000-0000-000000000001"));
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(Route);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
