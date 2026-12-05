using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.AI.Ollama;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Shared.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Integration.Offers.CvFeedback;

[Collection("Integration")]
public sealed class OllamaFallbackEndpointTests
{
    [Theory]
    [InlineData(true, Failure.Connection, 1)]
    [InlineData(false, Failure.Connection, 1)]
    [InlineData(true, Failure.Timeout, 1)]
    [InlineData(false, Failure.Timeout, 1)]
    [InlineData(true, Failure.ServerError, 1)]
    [InlineData(false, Failure.ServerError, 1)]
    [InlineData(true, Failure.InvalidJson, 2)]
    [InlineData(false, Failure.InvalidJson, 2)]
    public async Task Given_OllamaFailure_When_RequestingFeedbackAndReview_Then_UsesConfiguredFallback(
        bool fallbackEnabled, Failure failure, int attemptsPerRequest)
    {
        // Arrange
        var now = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        using var transport = new FailingOllamaHandler(failure);
        using var factory = new InternHubSqliteFactory(
            timeProvider: new FixedTimeProvider(now),
            configureTestServices: services => services.AddHttpClient<OllamaRecruiterEvaluationService>()
                .ConfigurePrimaryHttpMessageHandler(() => transport));
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Ai:Provider"] = "Ollama",
                ["Ai:Fallback:Enabled"] = fallbackEnabled.ToString(),
                ["Ai:Ollama:Endpoint"] = "http://ollama.example.test",
                ["Ai:Ollama:Model"] = "test-model"
            })));
        using var client = host.CreateClient();
        var student = new Student(Guid.NewGuid(), "AI Test Student", "student@example.test");
        var offer = new Offer("Offer", "Company", "C#, Docker", now.AddDays(10), 1,
            InternHubSqliteFactory.RecruiterId);
        var candidacy = new InternshipCandidacy(Guid.NewGuid(), student.Id, offer.Id, now,
            InternshipCandidacyStatus.Submitted);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
            db.AddRange(student, offer, candidacy);
            await db.SaveChangesAsync();
        }

        // Act
        var request = new { cvText = "I built APIs in C#." };
        using var feedback = await client.PostAsJsonAsync($"/api/v1/offers/{offer.Id}/cv-feedback", request);
        using var review = await client.PostAsJsonAsync($"/api/v1/candidacies/{candidacy.Id}/ai-review", request);

        // Assert
        transport.Calls.Should().Be(attemptsPerRequest * 2);
        foreach (var response in new[] { feedback, review })
        {
            if (fallbackEnabled)
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                response.Headers.GetValues("X-InternHub-AI-Provider").Should().Equal("Baseline");
                response.Headers.GetValues("X-InternHub-AI-Fallback").Should().Equal("true");
                var body = await response.Content.ReadFromJsonAsync<FeedbackSkills>();
                body!.MatchedSkills.Should().Equal("C#");
            }
            else
            {
                response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
                response.Headers.Contains("X-InternHub-AI-Fallback").Should().BeFalse();
                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
                problem!.Status.Should().Be(503);
                problem.Detail.Should().NotContain(request.cvText);
            }
        }
    }

    public enum Failure
    {
        Connection,
        Timeout,
        ServerError,
        InvalidJson
    }

    private sealed record FeedbackSkills(string[] MatchedSkills);

    private sealed class FailingOllamaHandler(Failure failure) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (failure == Failure.Connection)
            {
                throw new HttpRequestException("Connection refused.");
            }

            if (failure == Failure.Timeout)
            {
                throw new TaskCanceledException("Provider timeout.");
            }

            var response = failure == Failure.ServerError
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{invalid") };
            return Task.FromResult(response);
        }
    }
}
