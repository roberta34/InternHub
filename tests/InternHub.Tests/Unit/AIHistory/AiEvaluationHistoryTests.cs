using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.Shared;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class AiEvaluationHistoryTests
{
    private static readonly Guid StudentId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly Guid OfferId =
        Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly DateTime EvaluatedAtUtc =
        new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime ExpiresAtUtc =
        new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly IReadOnlyList<string> DefaultMatchedSkills = ["C#"];
    private static readonly IReadOnlyList<string> DefaultMissingSkills = ["Docker"];

    private const string Fingerprint =
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void Given_ValidData_When_CreatingHistory_Then_InitializesAllProperties()
    {
        // Arrange
        var matchedSkills = new[] { "C#", "SQL" };
        var missingSkills = new[] { "Docker" };

        // Act
        var result = CreateHistory(
            provider: " Ollama ",
            promptVersion: " prompt-v1 ",
            cvFingerprint: Fingerprint.ToUpperInvariant(),
            matchedSkills: matchedSkills,
            missingSkills: missingSkills,
            consentVersion: " consent-v1 ");

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().NotBeNull();
        result.Value!.Id.Should().NotBe(Guid.Empty);
        result.Value.StudentId.Should().Be(StudentId);
        result.Value.OfferId.Should().Be(OfferId);
        result.Value.Provider.Should().Be("Ollama");
        result.Value.PromptVersion.Should().Be("prompt-v1");
        result.Value.CvFingerprint.Should().Be(Fingerprint);
        result.Value.KeyVersion.Should().Be(1);
        result.Value.MatchedSkillsNormalized.Should().Equal("C#", "SQL");
        result.Value.MissingSkillsNormalized.Should().Equal("Docker");
        result.Value.EvaluatedAtUtc.Should().Be(EvaluatedAtUtc);
        result.Value.ExpiresAtUtc.Should().Be(ExpiresAtUtc);
        result.Value.ConsentVersion.Should().Be("consent-v1");
    }

    [Fact]
    public void Given_ValidData_When_CreatingMultipleHistories_Then_GeneratesUniqueNonEmptyIds()
    {
        // Arrange

        // Act
        var first = CreateHistory().Value!;
        var second = CreateHistory().Value!;

        // Assert
        first.Id.Should().NotBe(Guid.Empty);
        second.Id.Should().NotBe(Guid.Empty);
        second.Id.Should().NotBe(first.Id);
    }

    [Fact]
    public void Given_EmptyStudentId_When_CreatingHistory_Then_ReturnsValidation()
    {
        // Arrange
        var studentId = Guid.Empty;

        // Act
        var result = CreateHistory(studentId: studentId);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("StudentId must not be empty.");
    }

    [Fact]
    public void Given_EmptyOfferId_When_CreatingHistory_Then_ReturnsValidation()
    {
        // Arrange
        var offerId = Guid.Empty;

        // Act
        var result = CreateHistory(offerId: offerId);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("OfferId must not be empty.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_MissingProvider_When_CreatingHistory_Then_ReturnsValidation(string? provider)
    {
        // Arrange
        var missingProvider = provider!;

        // Act
        var result = CreateHistory(provider: missingProvider);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Provider is required.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_MissingPromptVersion_When_CreatingHistory_Then_ReturnsValidation(
        string? promptVersion)
    {
        // Arrange
        var missingPromptVersion = promptVersion!;

        // Act
        var result = CreateHistory(promptVersion: missingPromptVersion);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Prompt version is required.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_MissingConsentVersion_When_CreatingHistory_Then_ReturnsValidation(
        string? consentVersion)
    {
        // Arrange
        var missingConsentVersion = consentVersion!;

        // Act
        var result = CreateHistory(consentVersion: missingConsentVersion);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Consent version is required.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    public void Given_InvalidFingerprintLength_When_CreatingHistory_Then_ReturnsValidation(
        string fingerprint)
    {
        // Arrange
        var invalidFingerprint = fingerprint;

        // Act
        var result = CreateHistory(cvFingerprint: invalidFingerprint);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("CV fingerprint must be a valid SHA-256 hexadecimal value.");
    }

    [Fact]
    public void Given_NonHexFingerprint_When_CreatingHistory_Then_ReturnsValidation()
    {
        // Arrange
        var invalidFingerprint = new string('g', 64);

        // Act
        var result = CreateHistory(cvFingerprint: invalidFingerprint);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("CV fingerprint must be a valid SHA-256 hexadecimal value.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Given_NonPositiveKeyVersion_When_CreatingHistory_Then_ReturnsValidation(
        int keyVersion)
    {
        // Arrange
        var invalidKeyVersion = keyVersion;

        // Act
        var result = CreateHistory(keyVersion: invalidKeyVersion);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Key version must be greater than zero.");
    }

    [Fact]
    public void Given_NullMatchedSkills_When_CreatingHistory_Then_ReturnsValidation()
    {
        // Arrange
        IReadOnlyList<string>? matchedSkills = null;

        // Act
        var result = CreateHistoryForSkills(matchedSkills, DefaultMissingSkills);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Skill collections are required.");
    }

    [Fact]
    public void Given_NullMissingSkills_When_CreatingHistory_Then_ReturnsValidation()
    {
        // Arrange
        IReadOnlyList<string>? missingSkills = null;

        // Act
        var result = CreateHistoryForSkills(DefaultMatchedSkills, missingSkills);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Skill collections are required.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_EmptyOrWhitespaceMatchedSkill_When_CreatingHistory_Then_ReturnsValidation(
        string invalidSkill)
    {
        // Arrange
        IReadOnlyList<string> matchedSkills = [invalidSkill];

        // Act
        var result = CreateHistory(matchedSkills: matchedSkills);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Skills must not contain empty values.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_EmptyOrWhitespaceMissingSkill_When_CreatingHistory_Then_ReturnsValidation(
        string invalidSkill)
    {
        // Arrange
        IReadOnlyList<string> missingSkills = [invalidSkill];

        // Act
        var result = CreateHistory(missingSkills: missingSkills);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Skills must not contain empty values.");
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Given_NonUtcEvaluationTime_When_CreatingHistory_Then_ReturnsValidation(
        DateTimeKind kind)
    {
        // Arrange
        var nonUtcEvaluationTime = new DateTime(EvaluatedAtUtc.Ticks, kind);

        // Act
        var result = CreateHistory(evaluatedAtUtc: nonUtcEvaluationTime);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Evaluation and expiration dates must be UTC.");
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Given_NonUtcExpirationTime_When_CreatingHistory_Then_ReturnsValidation(
        DateTimeKind kind)
    {
        // Arrange
        var nonUtcExpirationTime = new DateTime(ExpiresAtUtc.Ticks, kind);

        // Act
        var result = CreateHistory(expiresAtUtc: nonUtcExpirationTime);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Evaluation and expiration dates must be UTC.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Given_ExpirationNotAfterEvaluation_When_CreatingHistory_Then_ReturnsValidation(
        int secondsFromEvaluation)
    {
        // Arrange
        var invalidExpiration = EvaluatedAtUtc.AddSeconds(secondsFromEvaluation);

        // Act
        var result = CreateHistory(expiresAtUtc: invalidExpiration);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Error.Should().Be("Expiration date must be after evaluation date.");
    }

    [Fact]
    public void GivenMutableSkillInputs_When_CreatingHistory_Then_CopiesTheirValues()
    {
        // Arrange
        var matchedSkills = new List<string> { "C#" };
        var missingSkills = new List<string> { "Docker" };

        // Act
        var history = CreateHistory(
            matchedSkills: matchedSkills,
            missingSkills: missingSkills).Value!;
        matchedSkills[0] = "Changed";
        matchedSkills.Add("Added");
        missingSkills.Clear();

        // Assert
        history.MatchedSkillsNormalized.Should().Equal("C#");
        history.MissingSkillsNormalized.Should().Equal("Docker");
    }

    [Fact]
    public void GivenCreatedHistory_When_MutatingSkillCollections_Then_RejectsChanges()
    {
        // Arrange
        var history = CreateHistory().Value!;
        var matchedSkills = (IList<string>)history.MatchedSkillsNormalized;
        var missingSkills = (IList<string>)history.MissingSkillsNormalized;

        // Act
        var addMatchedSkill = () => matchedSkills.Add("Docker");
        var replaceMissingSkill = () => missingSkills[0] = "SQL";

        // Assert
        matchedSkills.IsReadOnly.Should().BeTrue();
        missingSkills.IsReadOnly.Should().BeTrue();
        addMatchedSkill.Should().Throw<NotSupportedException>();
        replaceMissingSkill.Should().Throw<NotSupportedException>();
    }

    private static Result<AiEvaluationHistory> CreateHistory(
        Guid? studentId = null,
        Guid? offerId = null,
        string provider = "Baseline",
        string promptVersion = "prompt-v1",
        string cvFingerprint = Fingerprint,
        int keyVersion = 1,
        IReadOnlyList<string>? matchedSkills = null,
        IReadOnlyList<string>? missingSkills = null,
        DateTime? evaluatedAtUtc = null,
        DateTime? expiresAtUtc = null,
        string consentVersion = "consent-v1") =>
        AiEvaluationHistory.Create(
            studentId ?? StudentId,
            offerId ?? OfferId,
            provider,
            promptVersion,
            cvFingerprint,
            keyVersion,
            matchedSkills ?? DefaultMatchedSkills,
            missingSkills ?? DefaultMissingSkills,
            evaluatedAtUtc ?? EvaluatedAtUtc,
            expiresAtUtc ?? ExpiresAtUtc,
            consentVersion);

    private static Result<AiEvaluationHistory> CreateHistoryForSkills(
        IReadOnlyList<string>? matchedSkills,
        IReadOnlyList<string>? missingSkills) =>
        AiEvaluationHistory.Create(
            StudentId,
            OfferId,
            "Baseline",
            "prompt-v1",
            Fingerprint,
            1,
            matchedSkills!,
            missingSkills!,
            EvaluatedAtUtc,
            ExpiresAtUtc,
            "consent-v1");
}
