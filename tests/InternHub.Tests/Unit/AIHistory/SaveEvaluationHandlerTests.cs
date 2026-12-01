using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using InternHub.Api.Features.AIHistory.SaveEvaluation;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class SaveEvaluationHandlerTests
{
    private static readonly DateTime NowUtc =
        new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    private const int ConfiguredKeyVersion = 4;
    private const int ConfiguredRetentionDays = 45;
    private const string SyntheticCv = "Synthetic CV content for fingerprinting.";

    [Fact]
    public async Task Given_OptInOmitted_When_SavingEvaluation_Then_DoesNotSave()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService();
        var studentAccessGuard = new TrackingStudentAccessGuard();
        var handler = CreateHandler(repository, fingerprintService, studentAccessGuard);
        var command = CreateCommand(null) with
        {
            RawCvContent = null!,
            MatchedSkills = null!,
            MissingSkills = null!
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(new SaveEvaluationResponse(null, false));
        repository.AddCalls.Should().Be(0);
        fingerprintService.CallCount.Should().Be(0);
        studentAccessGuard.ResolveCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_OptedInStudent_When_SavingEvaluation_Then_UsesHmacClaimIdentityAndRetentionPolicy()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        var keyBytes = CreateTestKey();
        var encodedKey = Convert.ToBase64String(keyBytes);
        using var fingerprintService = new HmacSha256CvFingerprintService(
            CreateConfiguration(encodedKey, ConfiguredKeyVersion, ConfiguredRetentionDays));
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId),
            hasOptedIn: true) with
        {
            RawCvContent = SyntheticCv,
            MatchedSkills = [" C# ", ".NET", "c#"],
            MissingSkills = [" Docker "]
        };
        var expectedFingerprint = Convert.ToHexString(
                HMACSHA256.HashData(keyBytes, Encoding.UTF8.GetBytes(SyntheticCv)))
            .ToLowerInvariant();

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().Be(new SaveEvaluationResponse(repository.AddedHistory!.Id, true));
        repository.AddCalls.Should().Be(1);
        repository.AddedHistory!.StudentId.Should().Be(studentId);
        repository.AddedHistory.CvFingerprint.Should().Be(expectedFingerprint);
        repository.AddedHistory.KeyVersion.Should().Be(ConfiguredKeyVersion);
        repository.AddedHistory.EvaluatedAtUtc.Should().Be(NowUtc);
        repository.AddedHistory.ExpiresAtUtc.Should().Be(NowUtc.AddDays(ConfiguredRetentionDays));
        repository.AddedHistory.MatchedSkillsNormalized.Should().Equal("C#", ".NET");
        repository.AddedHistory.MissingSkillsNormalized.Should().Equal("Docker");
        System.Text.Json.JsonSerializer.Serialize(repository.AddedHistory)
            .Should()
            .NotContain(SyntheticCv);
        typeof(SaveEvaluationCommand).GetProperties()
            .Select(property => property.Name)
            .Should()
            .NotContain([
                "StudentId",
                "CvFingerprint",
                "KeyVersion",
                "ExpiresAtUtc",
                "Prompt",
                "Evidence",
                "Suggestions",
                "Summary",
                "RawAiResponse"
            ]);
    }

    [Fact]
    public async Task Given_OptedInUnauthenticatedUser_When_SavingEvaluation_Then_ReturnsUnauthorizedWithoutSaving()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService();
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(null, hasOptedIn: true) with
        {
            RawCvContent = SyntheticCv
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        repository.AddCalls.Should().Be(0);
        fingerprintService.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Given_OptedInRecruiter_When_SavingEvaluation_Then_ReturnsForbiddenWithoutSaving()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService();
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateRecruiterPrincipal(),
            hasOptedIn: true) with
        {
            RawCvContent = SyntheticCv
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        repository.AddCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_InvalidEvaluationMetadata_When_SavingEvaluation_Then_ReturnsValidationWithoutSaving()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = CreateHandler(repository, new FakeCvFingerprintService());
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            hasOptedIn: true) with
        {
            RawCvContent = SyntheticCv,
            MatchedSkills = [" "]
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        repository.AddCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Given_NullSkillCollection_When_SavingEvaluation_Then_RejectsBeforeFingerprinting(
        bool nullMatchedSkills)
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService();
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            hasOptedIn: true) with
        {
            MatchedSkills = nullMatchedSkills ? null! : ["C#"],
            MissingSkills = nullMatchedSkills ? ["Docker"] : null!,
            RawCvContent = SyntheticCv
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        fingerprintService.CallCount.Should().Be(0);
        repository.AddCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("\t")]
    public async Task Given_WhitespaceSkill_When_SavingEvaluation_Then_RejectsBeforeFingerprinting(
        string? invalidSkill)
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService();
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            hasOptedIn: true) with
        {
            MatchedSkills = [invalidSkill!],
            RawCvContent = SyntheticCv
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        fingerprintService.CallCount.Should().Be(0);
        repository.AddCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_RepositoryReturnsFailure_When_SavingEvaluation_Then_ReturnsGenericServiceUnavailable()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository
        {
            AddResult = false
        };
        var handler = CreateHandler(repository, new FakeCvFingerprintService());
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            hasOptedIn: true);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        result.Error.Should().Be("AI evaluation history could not be saved.");
        result.Error.Should().NotContain(SyntheticCv);
        repository.AddCalls.Should().Be(1);
    }

    [Fact]
    public async Task Given_FingerprintConfigurationUnavailable_When_SavingEvaluation_Then_ReturnsServiceUnavailableWithoutSaving()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var fingerprintService = new FakeCvFingerprintService(
            new InvalidOperationException("Fingerprint configuration is unavailable."));
        var handler = CreateHandler(repository, fingerprintService);
        var command = CreateCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(Guid.NewGuid()),
            hasOptedIn: true) with
        {
            RawCvContent = SyntheticCv
        };

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        result.Error.Should().NotContain("configuration");
        repository.AddCalls.Should().Be(0);
    }

    private static SaveEvaluationCommand CreateCommand(
        System.Security.Claims.ClaimsPrincipal? user,
        bool hasOptedIn = false) =>
        new(
            user,
            Guid.NewGuid(),
            SyntheticCv,
            "TestProvider",
            "prompt-v1",
            ["csharp"],
            ["sql"],
            "consent-v1",
            hasOptedIn);

    private static SaveEvaluationHandler CreateHandler(
        FakeAiEvaluationHistoryRepository repository,
        ICvFingerprintService fingerprintService,
        IStudentAccessGuard? studentAccessGuard = null) =>
        new(
            repository,
            studentAccessGuard ?? new ClaimsPrincipalStudentAccessGuard(),
            fingerprintService,
            new ConfiguredAiEvaluationHistoryRetentionPolicy(
                CreateConfiguration(
                    Convert.ToBase64String(CreateTestKey()),
                    ConfiguredKeyVersion,
                    ConfiguredRetentionDays)),
            new FixedTimeProvider(NowUtc));

    private static IConfiguration CreateConfiguration(
        string encodedKey,
        int keyVersion,
        int retentionDays) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"AIHistory:Fingerprint:CurrentKeyVersion"] = keyVersion.ToString(),
                [$"AIHistory:Fingerprint:Keys:{keyVersion}"] = encodedKey,
                ["AIHistory:Retention:Days"] = retentionDays.ToString()
            })
            .Build();

    private static byte[] CreateTestKey() =>
        Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();

    private sealed class FixedTimeProvider(DateTime nowUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(nowUtc);
    }

    private sealed class FakeCvFingerprintService : ICvFingerprintService, IDisposable
    {
        private readonly Exception? _exception;

        public FakeCvFingerprintService(Exception? exception = null)
        {
            _exception = exception;
        }

        public int CurrentKeyVersion => ConfiguredKeyVersion;
        public int CallCount { get; private set; }

        public CvFingerprint CreateFingerprint(string cvContent)
        {
            CallCount++;

            if (_exception is not null)
            {
                throw _exception;
            }

            return new CvFingerprint(new string('a', 64), ConfiguredKeyVersion);
        }

        public CvFingerprint CreateFingerprint(string cvContent, int keyVersion)
        {
            CallCount++;

            if (_exception is not null)
            {
                throw _exception;
            }

            return new CvFingerprint(new string('a', 64), keyVersion);
        }

        public void Dispose()
        {
        }
    }

    private sealed class TrackingStudentAccessGuard : IStudentAccessGuard
    {
        public int ResolveCalls { get; private set; }

        public Task<StudentAccessResult> ResolveAuthenticatedStudentAsync(
            System.Security.Claims.ClaimsPrincipal? user,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ResolveCalls++;
            return Task.FromResult(
                StudentAccessResult.Unauthorized("Authentication is required."));
        }

        public Task<StudentAccessResult> AuthorizeStudentAccessAsync(
            System.Security.Claims.ClaimsPrincipal? user,
            Guid requestedStudentId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(
                StudentAccessResult.Unauthorized("Authentication is required."));
        }
    }
}
