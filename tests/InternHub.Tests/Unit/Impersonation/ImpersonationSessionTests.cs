using FluentAssertions;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Identity.Impersonation;

namespace InternHub.Tests.Unit.Impersonation;

public sealed class ImpersonationSessionTests
{
    private static readonly DateTime CreatedUtc = new(2027, 3, 10, 10, 0, 0, DateTimeKind.Utc);
    private const string ValidOpaqueId = "opaque_session_identifier_0123456789abcdef";

    [Fact]
    public void Given_ValidInputs_When_CreatingSession_Then_ReturnsActiveSessionWithExpectedFields()
    {
        // Arrange
        var sessionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var expiresUtc = CreatedUtc.AddMinutes(15);

        // Act
        var result = ImpersonationSession.Create(
            sessionId,
            ValidOpaqueId,
            actorId,
            subjectId,
            studentId,
            "  Investigating support ticket SUP-401  ",
            CreatedUtc,
            expiresUtc);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().NotBeNull();
        result.Value!.Id.Should().Be(sessionId);
        result.Value.OpaqueSessionId.Should().Be(ValidOpaqueId);
        result.Value.ActorId.Should().Be(actorId);
        result.Value.SubjectId.Should().Be(subjectId);
        result.Value.SubjectStudentId.Should().Be(studentId);
        result.Value.Reason.Should().Be("Investigating support ticket SUP-401");
        result.Value.CreatedAtUtc.Should().Be(CreatedUtc);
        result.Value.ExpiresAtUtc.Should().Be(expiresUtc);
        result.Value.Status.Should().Be(ImpersonationSessionStatus.Active);
        result.Value.Version.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("abc")]
    [InlineData("Ticket\r\nInjected")]
    public void Given_InvalidOrMissingReason_When_CreatingSession_Then_ReturnsValidationFailure(string? reason)
    {
        // Arrange
        var expiresUtc = CreatedUtc.AddMinutes(15);

        // Act
        var result = ImpersonationSession.Create(
            Guid.NewGuid(),
            ValidOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            reason,
            CreatedUtc,
            expiresUtc);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
    }

    [Fact]
    public void Given_SameActorAndSubject_When_CreatingSession_Then_ReturnsForbidden()
    {
        // Arrange
        var sameUserId = Guid.NewGuid();

        // Act
        var result = ImpersonationSession.Create(
            Guid.NewGuid(),
            ValidOpaqueId,
            sameUserId,
            sameUserId,
            null,
            "Support ticket SUP-402",
            CreatedUtc,
            CreatedUtc.AddMinutes(15));

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
    }

    [Fact]
    public void Given_ActiveSession_When_StoppingBeforeExpiration_Then_TransitionsToStoppedAndCannotBeStoppedAgain()
    {
        // Arrange
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            ValidOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Support ticket SUP-403",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;
        var stopTime = CreatedUtc.AddMinutes(5);

        // Act
        var firstStop = session.Stop(stopTime);
        var secondStop = session.Stop(stopTime.AddMinutes(1));

        // Assert
        firstStop.Should().BeTrue();
        secondStop.Should().BeFalse();
        session.Status.Should().Be(ImpersonationSessionStatus.Stopped);
        session.EndedAtUtc.Should().Be(stopTime);
        session.Version.Should().Be(1);
    }

    [Fact]
    public void Given_ActiveSession_When_RevokingBeforeExpiration_Then_TransitionsToRevokedWithSanitizedReason()
    {
        // Arrange
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            ValidOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Support ticket SUP-404",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;
        var revokeTime = CreatedUtc.AddMinutes(3);

        // Act
        var revoked = session.Revoke(revokeTime, "Suspected session exposure");
        var subsequentStop = session.Stop(revokeTime.AddMinutes(1));

        // Assert
        revoked.Should().BeTrue();
        subsequentStop.Should().BeFalse();
        session.Status.Should().Be(ImpersonationSessionStatus.Revoked);
        session.EndedAtUtc.Should().Be(revokeTime);
        session.RevocationReason.Should().Be("Suspected session exposure");
        session.Version.Should().Be(1);
    }

    [Fact]
    public void Given_ExpiredTimestamp_When_MarkingExpired_Then_TransitionsToExpiredAndBlocksReuse()
    {
        // Arrange
        var expiresUtc = CreatedUtc.AddMinutes(15);
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            ValidOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Support ticket SUP-405",
            CreatedUtc,
            expiresUtc).Value!;

        // Act
        var expired = session.MarkExpired(expiresUtc);
        var stopAfterExpire = session.Stop(expiresUtc.AddSeconds(1));

        // Assert
        expired.Should().BeTrue();
        stopAfterExpire.Should().BeFalse();
        session.Status.Should().Be(ImpersonationSessionStatus.Expired);
        session.IsActiveAt(expiresUtc).Should().BeFalse();
        session.IsExpired(expiresUtc).Should().BeTrue();
    }

    [Fact]
    public void Given_CryptoOpaqueSessionIdGenerator_When_GeneratingIds_Then_ProducesUniqueHighEntropyUrlSafeTokens()
    {
        // Arrange
        var generator = new CryptoOpaqueSessionIdGenerator();

        // Act
        var first = generator.Generate();
        var second = generator.Generate();

        // Assert
        first.Length.Should().BeGreaterThanOrEqualTo(40);
        second.Length.Should().BeGreaterThanOrEqualTo(40);
        first.Should().NotBe(second);
        first.Should().NotContain("+").And.NotContain("/").And.NotContain("=");
    }

    [Fact]
    public void Given_ControlCharactersInAuditReason_When_CreatingAuditRecord_Then_SanitizesTextAndPreservesFields()
    {
        // Arrange
        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        // Act
        var record = ImpersonationAuditRecord.Create(
            actorId,
            subjectId,
            sessionId,
            ImpersonationAuditActions.SessionStart,
            "Ticket SUP-500\r\nFakeLogLine",
            ImpersonationAuditOutcome.Allowed,
            CreatedUtc);

        // Assert
        record.ActorId.Should().Be(actorId);
        record.SubjectId.Should().Be(subjectId);
        record.ImpersonationSessionId.Should().Be(sessionId);
        record.Action.Should().Be(ImpersonationAuditActions.SessionStart);
        record.Outcome.Should().Be(ImpersonationAuditOutcome.Allowed);
        record.OccurredAtUtc.Should().Be(CreatedUtc);
        record.Reason.Should().NotContain("\r").And.NotContain("\n");
    }
}
