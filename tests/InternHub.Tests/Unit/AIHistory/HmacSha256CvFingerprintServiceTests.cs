using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class HmacSha256CvFingerprintServiceTests
{
    private const string SyntheticCv = "Synthetic CV: backend intern, C#, SQLite.";
    private const int KeyVersionOne = 1;
    private const int KeyVersionTwo = 2;

    [Fact]
    public void Given_SameCvAndCurrentKey_When_CreatingFingerprint_Then_ReturnsDeterministicLowercaseSha256Hex()
    {
        // Arrange
        using var service = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1)));

        // Act
        var first = service.CreateFingerprint(SyntheticCv);
        var second = service.CreateFingerprint(SyntheticCv);

        // Assert
        first.Should().Be(second);
        first.Value.Should().MatchRegex("^[0-9a-f]{64}$");
        first.KeyVersion.Should().Be(KeyVersionOne);
    }

    [Fact]
    public void Given_ConfiguredKey_When_CreatingFingerprint_Then_UsesHmacSha256OverUtf8Content()
    {
        // Arrange
        var encodedKey = CreateTestKey(11);
        var key = Convert.FromBase64String(encodedKey);
        using var service = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, encodedKey));
        var expected = Convert.ToHexString(
                HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(SyntheticCv)))
            .ToLowerInvariant();

        // Act
        var result = service.CreateFingerprint(SyntheticCv);

        // Assert
        result.Value.Should().Be(expected);
    }

    [Fact]
    public void Given_DifferentKeys_When_CreatingFingerprint_Then_ReturnsDifferentValues()
    {
        // Arrange
        using var firstService = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1)));
        using var secondService = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(2)));

        // Act
        var first = firstService.CreateFingerprint(SyntheticCv);
        var second = secondService.CreateFingerprint(SyntheticCv);

        // Assert
        first.Value.Should().NotBe(second.Value);
    }

    [Fact]
    public void Given_MultipleConfiguredVersions_When_CreatingWithVersion_Then_UsesRequestedKey()
    {
        // Arrange
        using var service = CreateService(
            CurrentKeyVersion: KeyVersionTwo,
            (KeyVersionOne, CreateTestKey(1)),
            (KeyVersionTwo, CreateTestKey(2)));

        // Act
        var fingerprint = service.CreateFingerprint(SyntheticCv, KeyVersionOne);

        // Assert
        fingerprint.Should().Be(service.CreateFingerprint(SyntheticCv, KeyVersionOne));
        fingerprint.KeyVersion.Should().Be(KeyVersionOne);
        service.CurrentKeyVersion.Should().Be(KeyVersionTwo);
    }

    [Fact]
    public void Given_RotatedCurrentKeyAndRetainedPreviousKey_When_Fingerprinting_Then_CanUseBothVersions()
    {
        // Arrange
        using var beforeRotation = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1)));
        using var afterRotation = CreateService(
            CurrentKeyVersion: KeyVersionTwo,
            (KeyVersionOne, CreateTestKey(1)),
            (KeyVersionTwo, CreateTestKey(2)));
        var priorFingerprint = beforeRotation.CreateFingerprint(SyntheticCv);

        // Act
        var currentFingerprint = afterRotation.CreateFingerprint(SyntheticCv);
        var previousVersionFingerprint = afterRotation.CreateFingerprint(
            SyntheticCv,
            KeyVersionOne);

        // Assert
        afterRotation.CurrentKeyVersion.Should().Be(KeyVersionTwo);
        currentFingerprint.KeyVersion.Should().Be(KeyVersionTwo);
        currentFingerprint.Value.Should().NotBe(priorFingerprint.Value);
        previousVersionFingerprint.Should().Be(priorFingerprint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Given_MissingCvContent_When_CreatingFingerprint_Then_RejectsInput(string? cvContent)
    {
        // Arrange
        using var service = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1)));

        // Act
        var action = () => service.CreateFingerprint(cvContent!);

        // Assert
        action.Should().Throw<ArgumentException>()
            .WithParameterName("cvContent");
    }

    [Fact]
    public void Given_UnconfiguredKeyVersion_When_CreatingFingerprint_Then_RejectsVersion()
    {
        // Arrange
        using var service = CreateService(
            CurrentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1)));

        // Act
        var action = () => service.CreateFingerprint(SyntheticCv, 99);

        // Assert
        action.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("keyVersion");
    }

    [Fact]
    public void Given_NoKeysConfigured_When_CreatingFingerprint_Then_FailsWithoutFallback()
    {
        // Arrange
        var configuration = CreateConfiguration(currentKeyVersion: null);

        // Act
        using var service = new HmacSha256CvFingerprintService(configuration);
        var action = () => service.CreateFingerprint(SyntheticCv);

        // Assert
        action.Should().Throw<InvalidOperationException>()
            .WithMessage("AI history fingerprint keys are not configured.");
    }

    [Fact]
    public void Given_MissingCurrentKeyVersion_When_CreatingFingerprint_Then_FailsSafely()
    {
        // Arrange
        var configuration = CreateConfiguration(
            currentKeyVersion: null,
            (KeyVersionOne, CreateTestKey(1)));

        // Act
        using var service = new HmacSha256CvFingerprintService(configuration);
        var action = () => service.CreateFingerprint(SyntheticCv);

        // Assert
        action.Should().Throw<InvalidOperationException>()
            .WithMessage("The current AI history fingerprint key version is missing or unavailable.");
    }

    [Fact]
    public void Given_CurrentKeyVersionNotConfigured_When_CreatingFingerprint_Then_FailsSafely()
    {
        // Arrange
        var configuration = CreateConfiguration(
            currentKeyVersion: KeyVersionTwo,
            (KeyVersionOne, CreateTestKey(1)));

        // Act
        using var service = new HmacSha256CvFingerprintService(configuration);
        var action = () => service.CreateFingerprint(SyntheticCv);

        // Assert
        action.Should().Throw<InvalidOperationException>()
            .WithMessage("The current AI history fingerprint key version is missing or unavailable.");
    }

    [Fact]
    public void Given_KeyShorterThan256Bits_When_CreatingFingerprint_Then_RejectsKeyWithoutExposingIt()
    {
        // Arrange
        var shortKey = Convert.ToBase64String(new byte[31]);
        var configuration = CreateConfiguration(
            currentKeyVersion: KeyVersionOne,
            (KeyVersionOne, shortKey));

        // Act
        using var service = new HmacSha256CvFingerprintService(configuration);
        var action = () => service.CreateFingerprint(SyntheticCv);

        // Assert
        action.Should().Throw<InvalidOperationException>()
            .WithMessage("Each AI history fingerprint key must contain at least 256 bits.")
            .And.Message.Should().NotContain(shortKey);
    }

    [Fact]
    public void Given_InvalidBase64Key_When_CreatingFingerprint_Then_RejectsConfigurationWithoutExposingValue()
    {
        // Arrange
        const string invalidKey = "not-base64!";
        var configuration = CreateConfiguration(
            currentKeyVersion: KeyVersionOne,
            (KeyVersionOne, invalidKey));

        // Act
        using var service = new HmacSha256CvFingerprintService(configuration);
        var action = () => service.CreateFingerprint(SyntheticCv);

        // Assert
        action.Should().Throw<InvalidOperationException>()
            .WithMessage("An AI history fingerprint key is not valid Base64.")
            .And.Message.Should().NotContain(invalidKey);
    }

    [Fact]
    public void Given_ValidConfiguration_When_RegisteringFingerprintService_Then_RegistersSingletonInterface()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddCvFingerprinting(CreateConfiguration(
            currentKeyVersion: KeyVersionOne,
            (KeyVersionOne, CreateTestKey(1))));
        using var provider = services.BuildServiceProvider();

        // Act
        var first = provider.GetRequiredService<ICvFingerprintService>();
        var second = provider.GetRequiredService<ICvFingerprintService>();

        // Assert
        first.Should().BeSameAs(second);
        first.CurrentKeyVersion.Should().Be(KeyVersionOne);
    }

    private static HmacSha256CvFingerprintService CreateService(
        int CurrentKeyVersion,
        params (int Version, string Key)[] keys) =>
        new(CreateConfiguration(CurrentKeyVersion, keys));

    private static IConfiguration CreateConfiguration(
        int? currentKeyVersion,
        params (int Version, string Key)[] keys)
    {
        var values = new Dictionary<string, string?>();

        if (currentKeyVersion.HasValue)
        {
            values["AIHistory:Fingerprint:CurrentKeyVersion"] =
                currentKeyVersion.Value.ToString();
        }

        foreach (var (version, key) in keys)
        {
            values[$"AIHistory:Fingerprint:Keys:{version}"] = key;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private static string CreateTestKey(byte seed) =>
        Convert.ToBase64String(
            Enumerable.Range(0, 32)
                .Select(index => (byte)(seed + index))
                .ToArray());
}
