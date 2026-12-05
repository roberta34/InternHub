using FluentAssertions;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.DenyImpersonatedWrite;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Features.SupportImpersonation.StopImpersonation;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Domain.Students;
using InternHub.Tests.Unit.Impersonation.Fakes;
using InternHub.Tests.Unit.InternshipCandidacies.Fakes;
using InternHub.Tests.Unit.Offers.Fakes;
using InternHub.Tests.Unit.Students.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Unit.Impersonation;

public sealed class ImpersonationLifecycleAndReadHandlersTests
{
    private static readonly DateTime NowUtc = new(2027, 4, 2, 11, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_ActiveSession_When_OwnerReadsStudentProfile_Then_ReturnsProfileAndRecordsAllowedAudit()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        harness.StudentRepository.AddAndSave(new Student(studentId, "Elena Popescu", "elena@example.test"));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, studentId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-301"));

        // Act
        var profile = await harness.ReadProfileHandler.HandleAsync(
            new ReadImpersonatedStudentProfileQuery(admin, started.Value!.OpaqueSessionId));

        // Assert
        profile.Status.Should().Be(ResultStatus.Success);
        profile.Value!.ActorId.Should().Be(adminId);
        profile.Value.SubjectId.Should().Be(subjectUserId);
        profile.Value.StudentId.Should().Be(studentId);
        profile.Value.FullName.Should().Be("Elena Popescu");
        profile.Value.IsReadOnlyImpersonation.Should().BeTrue();
        harness.AuditStore.Records.Should().Contain(record =>
            record.ActorId == adminId &&
            record.SubjectId == subjectUserId &&
            record.ImpersonationSessionId == started.Value.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
    }

    [Fact]
    public async Task Given_ActiveSession_When_OwnerReadsStudentCandidacies_Then_ReturnsSubjectCandidaciesOnly()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var otherStudentId = Guid.NewGuid();
        var offer = new Offer("Backend Intern", "Acme", "C#", NowUtc.AddDays(10), 2);
        harness.OfferRepository.AddAndSave(offer);
        harness.StudentRepository.AddAndSave(new Student(studentId, "Student One", "one@example.test"));
        harness.StudentRepository.AddAndSave(new Student(otherStudentId, "Student Two", "two@example.test"));
        harness.CandidacyRepository.AddAndSave(new InternshipCandidacy(
            Guid.NewGuid(), studentId, offer.Id, NowUtc.AddDays(-1), InternshipCandidacyStatus.Submitted));
        harness.CandidacyRepository.AddAndSave(new InternshipCandidacy(
            Guid.NewGuid(), otherStudentId, offer.Id, NowUtc.AddDays(-1), InternshipCandidacyStatus.Submitted));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, studentId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-302"));

        // Act
        var candidacies = await harness.ReadCandidaciesHandler.HandleAsync(
            new ReadImpersonatedStudentCandidaciesQuery(admin, started.Value!.OpaqueSessionId));

        // Assert
        candidacies.Status.Should().Be(ResultStatus.Success);
        candidacies.Value!.Candidacies.Should().ContainSingle();
        candidacies.Value.Candidacies[0].OfferTitle.Should().Be("Backend Intern");
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.SupportReadStudentCandidacies &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
    }

    [Fact]
    public async Task Given_ActiveSessionForSubjectA_When_RequestingSubjectBStudentId_Then_DeniesCrossSubjectAccess()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectAId = Guid.NewGuid();
        var studentAId = Guid.NewGuid();
        var studentBId = Guid.NewGuid();
        harness.StudentRepository.AddAndSave(new Student(studentAId, "Student A", "a@example.test"));
        harness.StudentRepository.AddAndSave(new Student(studentBId, "Student B", "b@example.test"));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectAId, studentAId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectAId, "Support ticket SUP-303"));

        // Act
        var result = await harness.ReadProfileHandler.HandleAsync(
            new ReadImpersonatedStudentProfileQuery(admin, started.Value!.OpaqueSessionId, studentBId));

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        harness.AuditStore.Records.Should().Contain(record =>
            record.ActorId == adminId &&
            record.SubjectId == subjectAId &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("Cross-subject", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Given_ActiveSession_When_DifferentAdminAccessesOrStopsSession_Then_ReturnsForbiddenAndAuditsDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var adminAId = Guid.NewGuid();
        var adminBId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var adminA = ImpersonationPrincipalFactory.Admin(adminAId);
        var adminB = ImpersonationPrincipalFactory.Admin(adminBId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(adminA, subjectUserId, "Support ticket SUP-304"));

        // Act
        var statusResult = await harness.GetHandler.HandleByIdAsync(
            new GetImpersonationSessionByIdQuery(adminB, started.Value!.OpaqueSessionId));
        var stopResult = await harness.StopHandler.HandleStopAsync(
            new StopImpersonationCommand(adminB, started.Value.OpaqueSessionId));

        // Assert
        statusResult.Status.Should().Be(ResultStatus.Forbidden);
        stopResult.Status.Should().Be(ResultStatus.Forbidden);
        harness.AuditStore.Records.Count(record =>
            record.ActorId == adminBId &&
            record.ImpersonationSessionId == started.Value.SessionId &&
            record.Outcome == ImpersonationAuditOutcome.Denied).Should().Be(2);
    }

    [Fact]
    public async Task Given_ExpiredSession_When_ReadingProfile_Then_MarksExpiredDeniesReadAndAuditsBoth()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        harness.StudentRepository.AddAndSave(new Student(studentId, "Student Exp", "exp@example.test"));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, studentId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-305", DurationMinutes: 10));
        harness.TimeProvider.Advance(TimeSpan.FromMinutes(10));

        // Act
        var readResult = await harness.ReadProfileHandler.HandleAsync(
            new ReadImpersonatedStudentProfileQuery(admin, started.Value!.OpaqueSessionId));

        // Assert
        readResult.Status.Should().Be(ResultStatus.Forbidden);
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.SessionExpire &&
            record.Outcome == ImpersonationAuditOutcome.Expired);
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_RevokedSession_When_ReadingProfile_Then_ReturnsForbiddenAndRecordsDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        harness.StudentRepository.AddAndSave(new Student(studentId, "Student Rev", "rev@example.test"));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, studentId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-306"));
        var revoked = await harness.StopHandler.HandleRevokeAsync(
            new RevokeImpersonationCommand(admin, started.Value!.OpaqueSessionId, "Security precaution"));

        // Act
        var readResult = await harness.ReadProfileHandler.HandleAsync(
            new ReadImpersonatedStudentProfileQuery(admin, started.Value.OpaqueSessionId));

        // Assert
        revoked.Status.Should().Be(ResultStatus.Success);
        revoked.Value!.Status.Should().Be(ImpersonationSessionStatus.Revoked);
        readResult.Status.Should().Be(ResultStatus.Forbidden);
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.SessionRevoke &&
            record.Outcome == ImpersonationAuditOutcome.Revoked);
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_ActiveSession_When_AttemptingWriteOperation_Then_ReturnsForbiddenAndAuditsWriteDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-307"));

        // Act
        var result = await harness.DenyWriteHandler.HandleAsync(
            new DenyImpersonatedWriteCommand(
                admin,
                started.Value!.OpaqueSessionId,
                SupportImpersonationOperation.UpdateStudent,
                "PUT"));

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        harness.AuditStore.Records.Should().Contain(record =>
            record.Action == ImpersonationAuditActions.WriteOperationDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.ImpersonationSessionId == started.Value.SessionId);
    }

    [Fact]
    public async Task Given_AuditFailureOnStop_When_StoppingSession_Then_ReturnsServiceUnavailableAndRestoresActiveState()
    {
        // Arrange
        var harness = CreateHarness(new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionStop));
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-308"));

        // Act
        var stopResult = await harness.StopHandler.HandleStopAsync(
            new StopImpersonationCommand(admin, started.Value!.OpaqueSessionId));

        // Assert
        stopResult.Status.Should().Be(ResultStatus.ServiceUnavailable);
        var session = await harness.SessionStore.FindByOpaqueIdAsync(started.Value.OpaqueSessionId);
        session!.Status.Should().Be(ImpersonationSessionStatus.Active);
        session.EndedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Given_AuditFailureOnRevoke_When_RevokingSession_Then_ReturnsServiceUnavailableAndRestoresActiveState()
    {
        // Arrange
        var harness = CreateHarness(new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionRevoke));
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-309"));

        // Act
        var revokeResult = await harness.StopHandler.HandleRevokeAsync(
            new RevokeImpersonationCommand(admin, started.Value!.OpaqueSessionId, "Security alert"));

        // Assert
        revokeResult.Status.Should().Be(ResultStatus.ServiceUnavailable);
        var session = await harness.SessionStore.FindByOpaqueIdAsync(started.Value.OpaqueSessionId);
        session!.Status.Should().Be(ImpersonationSessionStatus.Active);
        session.RevocationReason.Should().BeNull();
    }

    [Fact]
    public async Task Given_AuditFailureOnExpire_When_ReadingExpiredSession_Then_ReturnsServiceUnavailableWithoutUnauditedExpiration()
    {
        // Arrange
        var harness = CreateHarness(new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionExpire));
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        harness.StudentRepository.AddAndSave(new Student(studentId, "Student Exp Fail", "exp-fail@example.test"));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, studentId, null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-310", DurationMinutes: 10));
        harness.TimeProvider.Advance(TimeSpan.FromMinutes(10));

        // Act
        var readResult = await harness.ReadProfileHandler.HandleAsync(
            new ReadImpersonatedStudentProfileQuery(admin, started.Value!.OpaqueSessionId));

        // Assert
        readResult.Status.Should().Be(ResultStatus.ServiceUnavailable);
        var session = await harness.SessionStore.FindByOpaqueIdAsync(started.Value.OpaqueSessionId);
        session!.Status.Should().Be(ImpersonationSessionStatus.Active);
    }

    [Fact]
    public async Task Given_AuditFailureOnWriteDenial_When_DenyingSupportWrite_Then_ReturnsServiceUnavailable()
    {
        // Arrange
        var harness = CreateHarness(new FailingImpersonationAuditStore(ImpersonationAuditActions.WriteOperationDenied));
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var started = await harness.StartHandler.HandleAsync(
            new StartImpersonationCommand(admin, subjectUserId, "Support ticket SUP-311"));

        // Act
        var writeResult = await harness.DenyWriteHandler.HandleAsync(
            new DenyImpersonatedWriteCommand(
                admin,
                started.Value!.OpaqueSessionId,
                SupportImpersonationOperation.UpdateStudent,
                "PUT"));

        // Assert
        writeResult.Status.Should().Be(ResultStatus.ServiceUnavailable);
    }

    private static Harness CreateHarness(IImpersonationAuditStore? customAuditStore = null)
    {
        var timeProvider = new ControllableTimeProvider(NowUtc);
        var defaultAuditStore = new FakeImpersonationAuditStore();
        var activeAuditStore = customAuditStore ?? defaultAuditStore;
        var sessionStore = new InMemoryImpersonationSessionStore(activeAuditStore);
        var subjectDirectory = new FakeImpersonationSubjectDirectory();
        var studentRepository = new FakeStudentRepository();
        var candidacyRepository = new FakeInternshipCandidacyRepository();
        var offerRepository = new FakeOfferRepository();
        var authorizer = new AllowlistImpersonationOperationAuthorizer();
        var validator = new ImpersonationSessionValidator(
            new ClaimsPrincipalImpersonationActorGuard(),
            sessionStore,
            activeAuditStore,
            timeProvider);

        var startHandler = new StartImpersonationHandler(
            validator,
            sessionStore,
            activeAuditStore,
            subjectDirectory,
            new FakeOpaqueSessionIdGenerator(),
            timeProvider,
            Options.Create(new ImpersonationOptions()),
            NullLogger<StartImpersonationHandler>.Instance);

        var getHandler = new GetImpersonationSessionHandler(
            validator,
            sessionStore,
            timeProvider);

        var stopHandler = new StopImpersonationHandler(
            validator,
            sessionStore,
            activeAuditStore,
            timeProvider,
            NullLogger<StopImpersonationHandler>.Instance);

        var readProfileHandler = new ReadImpersonatedStudentProfileHandler(
            validator,
            authorizer,
            activeAuditStore,
            studentRepository,
            timeProvider);

        var readCandidaciesHandler = new ReadImpersonatedStudentCandidaciesHandler(
            validator,
            authorizer,
            activeAuditStore,
            studentRepository,
            candidacyRepository,
            offerRepository,
            timeProvider);

        var denyWriteHandler = new DenyImpersonatedWriteHandler(
            validator,
            authorizer,
            activeAuditStore,
            timeProvider);

        return new Harness(
            startHandler,
            getHandler,
            stopHandler,
            readProfileHandler,
            readCandidaciesHandler,
            denyWriteHandler,
            sessionStore,
            defaultAuditStore,
            subjectDirectory,
            studentRepository,
            candidacyRepository,
            offerRepository,
            timeProvider);
    }

    private sealed record Harness(
        StartImpersonationHandler StartHandler,
        GetImpersonationSessionHandler GetHandler,
        StopImpersonationHandler StopHandler,
        ReadImpersonatedStudentProfileHandler ReadProfileHandler,
        ReadImpersonatedStudentCandidaciesHandler ReadCandidaciesHandler,
        DenyImpersonatedWriteHandler DenyWriteHandler,
        IImpersonationSessionStore SessionStore,
        FakeImpersonationAuditStore AuditStore,
        FakeImpersonationSubjectDirectory SubjectDirectory,
        FakeStudentRepository StudentRepository,
        FakeInternshipCandidacyRepository CandidacyRepository,
        FakeOfferRepository OfferRepository,
        ControllableTimeProvider TimeProvider);
}
