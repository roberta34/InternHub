using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using FluentAssertions;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Api.Features.InternshipCandidacies.DecideInternshipCandidacy;
using InternHub.Api.Features.InternshipCandidacies.ReviewCandidacyWithAi;
using InternHub.Api.Features.Offers.CreateOffer;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Integration.InternshipCandidacies.RecruiterAccess;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    public async Task Given_AdminCaller_When_ReadingInsightsAndCallingRecruiterEndpoints_Then_OnlyInsightsIsAllowed()
    {
        // Arrange
        var adminId = Guid.NewGuid().ToString("D");
        using var factory = RecruiterAccessTestHost.CreateFactory(
            [new Claim("role", "Admin"), new Claim("sub", adminId), new Claim(ClaimTypes.NameIdentifier, adminId)],
            new CapturingLoggerProvider(),
            services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(NowUtc));
            });
        using var client = factory.CreateClient();
        var candidacyId = Guid.NewGuid();

        // Act
        using var insights = await client.GetAsync(Route);
        using var create = await client.PostAsJsonAsync("/api/v1/offers",
            new CreateOfferRequest("Internship", "Company", "C#", NowUtc.AddDays(10).UtcDateTime, 2));
        using var decision = await client.PostAsJsonAsync($"/api/v1/candidacies/{candidacyId}/decision",
            new DecideInternshipCandidacyRequest("Shortlist"));
        using var review = await client.PostAsJsonAsync($"/api/v1/candidacies/{candidacyId}/ai-review",
            new ReviewCandidacyWithAiRequest("Built an API in C#."));

        // Assert
        insights.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await insights.Content.ReadFromJsonAsync<GetSkillGapInsightsResponse>();
        body!.Status.Should().Be("InsufficientData");
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        decision.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        review.StatusCode.Should().Be(HttpStatusCode.Forbidden);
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
