using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.AIHistory.GetMyHistory;
using InternHub.Api.Features.Offers.CvFeedback;
using InternHub.Api.Features.RecruiterEvaluation;
using InternHub.Api.Infrastructure.AI.Fallback;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Shared.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Tests.Integration.AIHistory;

[Collection("Integration")]
public sealed class AiHistoryHttpPrivacyIntegrationTests
{
    private static readonly DateTime OfferDeadline =
        new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

    private const string SyntheticCv =
        "SYNTHETIC_CV_PRIVATE_CONTENT_4f9d3a";
    private const string SyntheticPrompt =
        "SYNTHETIC_PROMPT_PRIVATE_CONTENT_2a6e8c";
    private const string SyntheticSuggestion =
        "SYNTHETIC_AI_SUGGESTION_PRIVATE_CONTENT_7c1b5e";
    private const string SyntheticSummary =
        "SYNTHETIC_AI_SUMMARY_PRIVATE_CONTENT_9d3f2a";
    private const string ConsentVersion = "synthetic-consent-v1";
    private static readonly string SyntheticHmacKey = Convert.ToBase64String(
        Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

    [Fact]
    public async Task Given_StudentOptsIn_When_RequestingFeedback_Then_HistoryIsReadableAndContainsNoSensitivePayload()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var evaluator = new EvaluationSpy();
        using var factory = CreateFactory(
            evaluator,
            studentId: studentId);
        using var client = factory.CreateClient();
        var offer = await SeedOffer(factory);

        // Act
        using var feedbackResponse = await client.PostAsJsonAsync(
            $"/api/v1/offers/{offer.Id}/cv-feedback",
            new { cvText = SyntheticCv, saveToHistory = true });
        using var historyResponse = await client.GetAsync("/api/v1/ai-history");
        var history = await historyResponse.Content.ReadFromJsonAsync<GetMyHistoryResponse[]>();

        // Assert
        feedbackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        feedbackResponse.Headers.GetValues("X-InternHub-AI-History").Should().Equal("saved");
        historyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        history.Should().ContainSingle();
        history![0].Provider.Should().Be("Baseline");
        history[0].PromptVersion.Should().Be("keyword-baseline-v1");
        history[0].MatchedSkills.Should().Equal("SyntheticSkillA");
        history[0].MissingSkills.Should().Equal("SyntheticSkillB");
        evaluator.Calls.Should().Be(1);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var persistedValues = await ReadPersistedHistoryValues(db);
        persistedValues.Should().NotContain(SyntheticCv);
        persistedValues.Should().NotContain(SyntheticPrompt);
        persistedValues.Should().NotContain(SyntheticSuggestion);
        persistedValues.Should().NotContain(SyntheticSummary);
        persistedValues.Should().NotContain(SyntheticHmacKey);
        (await db.AiEvaluationHistories.AsNoTracking().SingleAsync())
            .StudentId.Should().Be(studentId);
    }

    [Fact]
    public async Task Given_HistoryWriteFails_When_StudentOptsIn_Then_ReturnsFeedbackWithFailedHeader()
    {
        // Arrange
        using var factory = CreateFactory(new EvaluationSpy(), studentId: Guid.NewGuid());
        using var client = factory.CreateClient();
        var offer = await SeedOffer(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TRIGGER RejectHistoryInsert BEFORE INSERT ON AiEvaluationHistories
                BEGIN SELECT RAISE(ABORT, 'Synthetic history write failure'); END;
                """);
        }

        // Act
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/offers/{offer.Id}/cv-feedback",
            new { cvText = SyntheticCv, saveToHistory = true });
        var body = await response.Content.ReadFromJsonAsync<CvFeedbackResponse>();

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("X-InternHub-AI-History").Should().Equal("failed");
        body!.MatchedSkills.Should().Equal("SyntheticSkillA");
        body.Summary.Should().Be(SyntheticSummary);
        using var verification = factory.Services.CreateScope();
        var verificationDb = verification.ServiceProvider.GetRequiredService<InternHubDbContext>();
        (await verificationDb.AiEvaluationHistories.AsNoTracking().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Given_FallbackUsesBaseline_When_StudentOptsIn_Then_HistoryRecordsSuccessfulBaselineVersion()
    {
        // Arrange
        var evaluator = new EvaluationSpy(
            provider: "Baseline",
            version: "keyword-baseline-v1",
            fallbackUsed: true);
        using var factory = CreateFactory(
            evaluator,
            studentId: Guid.NewGuid());
        using var client = factory.CreateClient();
        var offer = await SeedOffer(factory);

        // Act
        using var feedbackResponse = await client.PostAsJsonAsync(
            $"/api/v1/offers/{offer.Id}/cv-feedback",
            new { cvText = SyntheticCv, saveToHistory = true });
        using var historyResponse = await client.GetAsync("/api/v1/ai-history");
        var history = await historyResponse.Content.ReadFromJsonAsync<GetMyHistoryResponse[]>();

        // Assert
        feedbackResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        historyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        history.Should().ContainSingle();
        history![0].Provider.Should().Be("Baseline");
        history[0].PromptVersion.Should().Be("keyword-baseline-v1");
        evaluator.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Given_AnonymousUserOptsIn_When_RequestingFeedback_Then_ReturnsUnauthorizedBeforeEvaluation()
    {
        // Arrange
        var evaluator = new EvaluationSpy();
        using var factory = CreateFactory(
            evaluator,
            authenticated: false);
        using var client = factory.CreateClient();
        var offer = await SeedOffer(factory);

        // Act
        using var response = await client.PostAsJsonAsync(
            $"/api/v1/offers/{offer.Id}/cv-feedback",
            new { cvText = SyntheticCv, saveToHistory = true });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.Contains("X-InternHub-AI-History").Should().BeFalse();
        evaluator.Calls.Should().Be(0);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        (await db.AiEvaluationHistories.AsNoTracking().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentBHasHistory_When_StudentAReadsAndDeletes_Then_BCannotAccessOrDeleteAHistory()
    {
        // Arrange
        using var database = new TemporarySqliteDatabase();
        var studentA = Guid.NewGuid();
        var studentB = Guid.NewGuid();
        var evaluatorB = new EvaluationSpy();
        Guid offerId;

        using (var studentBFactory = CreateFactory(
                   evaluatorB,
                   studentId: studentB,
                   sqliteConnectionString: database.ConnectionString))
        using (var studentBClient = studentBFactory.CreateClient())
        {
            var offer = await SeedOffer(studentBFactory);
            offerId = offer.Id;
            using var saveResponse = await studentBClient.PostAsJsonAsync(
                $"/api/v1/offers/{offer.Id}/cv-feedback",
                new { cvText = SyntheticCv, saveToHistory = true });
            saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var evaluatorA = new EvaluationSpy();
        using (var studentAFactory = CreateFactory(
                   evaluatorA,
                   studentId: studentA,
                   sqliteConnectionString: database.ConnectionString))
        using (var studentAClient = studentAFactory.CreateClient())
        {
            // Act
            using var readResponse = await studentAClient.GetAsync("/api/v1/ai-history");
            var studentAHistory =
                await readResponse.Content.ReadFromJsonAsync<GetMyHistoryResponse[]>();
            using var deleteResponse = await studentAClient.DeleteAsync("/api/v1/ai-history");

            // Assert
            readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            studentAHistory.Should().BeEmpty();
            deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
            (await deleteResponse.Content.ReadAsByteArrayAsync()).Should().BeEmpty();

            using var scope = studentAFactory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
            var persisted = await db.AiEvaluationHistories.AsNoTracking().ToListAsync();
            persisted.Should().ContainSingle();
            persisted[0].StudentId.Should().Be(studentB);
            persisted[0].OfferId.Should().Be(offerId);
        }

        using var studentBRestartedFactory = CreateFactory(
            new EvaluationSpy(),
            studentId: studentB,
            sqliteConnectionString: database.ConnectionString);
        using var studentBRestartedClient = studentBRestartedFactory.CreateClient();
        using var verifyResponse = await studentBRestartedClient.GetAsync("/api/v1/ai-history");
        var studentBHistory =
            await verifyResponse.Content.ReadFromJsonAsync<GetMyHistoryResponse[]>();

        verifyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        studentBHistory.Should().ContainSingle()
            .Which.OfferId.Should().Be(offerId);
    }

    [Fact]
    public async Task Given_StudentOwnsHistory_When_DeletingTwice_Then_ReturnsNoContentAndRemovesSqliteRow()
    {
        // Arrange
        var evaluator = new EvaluationSpy();
        using var factory = CreateFactory(
            evaluator,
            studentId: Guid.NewGuid());
        using var client = factory.CreateClient();
        var offer = await SeedOffer(factory);
        using var saveResponse = await client.PostAsJsonAsync(
            $"/api/v1/offers/{offer.Id}/cv-feedback",
            new { cvText = SyntheticCv, saveToHistory = true });
        saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        using var firstDelete = await client.DeleteAsync("/api/v1/ai-history");
        using var secondDelete = await client.DeleteAsync("/api/v1/ai-history");

        // Assert
        firstDelete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        secondDelete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await firstDelete.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
        (await secondDelete.Content.ReadAsByteArrayAsync()).Should().BeEmpty();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        (await db.AiEvaluationHistories.AsNoTracking().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentHistoryWasSaved_When_HostRestarts_Then_HistorySurvivesInSqlite()
    {
        // Arrange
        using var database = new TemporarySqliteDatabase();
        var studentId = Guid.NewGuid();
        Guid offerId;
        using (var firstFactory = CreateFactory(
                   new EvaluationSpy(),
                   studentId: studentId,
                   sqliteConnectionString: database.ConnectionString))
        using (var firstClient = firstFactory.CreateClient())
        {
            var offer = await SeedOffer(firstFactory);
            offerId = offer.Id;
            using var saveResponse = await firstClient.PostAsJsonAsync(
                $"/api/v1/offers/{offer.Id}/cv-feedback",
                new { cvText = SyntheticCv, saveToHistory = true });
            saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            using var recreatedScope = firstFactory.Services.CreateScope();
            var recreatedDb = recreatedScope.ServiceProvider
                .GetRequiredService<InternHubDbContext>();
            (await recreatedDb.AiEvaluationHistories.AsNoTracking().CountAsync())
                .Should().Be(1);
        }

        var restartedFactory = CreateFactory(
            new EvaluationSpy(),
            studentId: studentId,
            sqliteConnectionString: database.ConnectionString);
        using (restartedFactory)
        using (var restartedClient = restartedFactory.CreateClient())
        {
            // Act
            using var response = await restartedClient.GetAsync("/api/v1/ai-history");
            var history = await response.Content.ReadFromJsonAsync<GetMyHistoryResponse[]>();

            // Assert
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            history.Should().ContainSingle()
                .Which.OfferId.Should().Be(offerId);
        }
    }

    private static InternHubSqliteFactory CreateFactory(
        EvaluationSpy evaluator,
        Guid? studentId = null,
        bool authenticated = true,
        string? sqliteConnectionString = null) =>
        new(
            timeProvider: new FixedTimeProvider(OfferDeadline.AddDays(-1)),
            configureTestServices: services =>
            {
                services.RemoveAll<IRecruiterEvaluationService>();
                services.AddSingleton(evaluator);
                services.AddScoped<IRecruiterEvaluationService>(serviceProvider =>
                    new ProvenanceFakeRecruiterEvaluationService(
                        evaluator,
                        serviceProvider.GetRequiredService<AiExecutionTrace>(),
                        serviceProvider.GetRequiredService<IAiEvaluationVersionContext>()));
                services.RemoveAll<IConfiguration>();
                services.AddSingleton<IConfiguration>(CreateTestConfiguration());
            },
            authenticateRecruiter: authenticated,
            studentId: studentId,
            sqliteConnectionString: sqliteConnectionString);

    private static IConfiguration CreateTestConfiguration()
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AIHistory:Fingerprint:Keys:3"] = SyntheticHmacKey,
                ["AIHistory:Fingerprint:CurrentKeyVersion"] = "3",
                ["AIHistory:Retention:Days"] = "30",
                ["AIHistory:Evaluation:ConsentVersion"] = ConsentVersion,
                ["AIHistory:Cleanup:Enabled"] = "false",
                ["AIHistory:Cleanup:IntervalSeconds"] = "86400"
            })
            .Build();
    }

    private static async Task<Offer> SeedOffer(InternHubSqliteFactory factory)
    {
        var offer = new Offer(
            "Synthetic Internship",
            "Synthetic Company",
            "SyntheticSkillA, SyntheticSkillB",
            OfferDeadline,
            1);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer;
    }

    private static async Task<string> ReadPersistedHistoryValues(InternHubDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id || '|' || StudentId || '|' || OfferId || '|' || Provider || '|' ||
                   PromptVersion || '|' || CvFingerprint || '|' || KeyVersion || '|' ||
                   MatchedSkillsNormalized || '|' || MissingSkillsNormalized || '|' ||
                   EvaluatedAtUtc || '|' || ExpiresAtUtc || '|' || ConsentVersion
            FROM AiEvaluationHistories;
            """;
        var value = await command.ExecuteScalarAsync();
        return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
            ?? string.Empty;
    }

    private sealed class EvaluationSpy(
        string provider = "Baseline",
        string version = "keyword-baseline-v1",
        bool fallbackUsed = false)
    {
        public int Calls { get; private set; }
        public string Provider { get; } = provider;
        public string Version { get; } = version;
        public bool FallbackUsed { get; } = fallbackUsed;

        public void RecordCall() => Calls++;
    }

    private sealed class ProvenanceFakeRecruiterEvaluationService(
        EvaluationSpy spy,
        AiExecutionTrace executionTrace,
        IAiEvaluationVersionContext versionContext) : IRecruiterEvaluationService
    {
        public Task<RecruiterEvaluationResult> AnalyzeAsync(
            string cvContent,
            string offerRequirements,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            spy.RecordCall();
            executionTrace.Reset();
            versionContext.BeginEvaluation();
            versionContext.Record(spy.Provider, spy.Version);
            executionTrace.Provider = spy.Provider;
            executionTrace.FallbackUsed = spy.FallbackUsed;
            return Task.FromResult(new RecruiterEvaluationResult(
                ["SyntheticSkillA"],
                ["SyntheticSkillB"],
                [SyntheticSuggestion],
                SyntheticSummary));
        }
    }

    private sealed class TemporarySqliteDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"internhub-ai-history-http-{Guid.NewGuid():N}.db");

        public string ConnectionString => $"Data Source={_path};Pooling=False";

        public void Dispose()
        {
            DeleteIfExists(_path);
            DeleteIfExists($"{_path}-wal");
            DeleteIfExists($"{_path}-shm");
        }

        private static void DeleteIfExists(string path)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
