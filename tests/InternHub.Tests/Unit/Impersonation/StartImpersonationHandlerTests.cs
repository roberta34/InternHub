using FluentAssertions;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Tests.Unit.Impersonation.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Unit.Impersonation;

public sealed class StartImpersonationHandlerTests
{
    private static readonly DateTime NowUtc = new(2027, 4, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_UnauthenticatedCaller_When_StartingImpersonation_Then_ReturnsUnauthorizedAndCreatesNoSession()
    {
        // Arrange
        var harness = CreateHarness();
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Anonymous(),
            Guid.NewGuid(),
            "Support ticket SUP-100");

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        harness.SessionStore.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Given_AuthenticatedNonAdmin_When_StartingImpersonation_Then_ReturnsForbiddenAndRecordsAuditDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var callerId = Guid.NewGuid();
        var targetId = Guid.NewGuid();
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Student(callerId, Guid.NewGuid()),
            targetId,
            "Support ticket SUP-101");

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        harness.SessionStore.Sessions.Should().BeEmpty();
        harness.AuditStore.Records.Should().ContainSingle(record =>
            record.ActorId == callerId &&
            record.SubjectId == targetId &&
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_AuthorizedAdminAndStudentSubject_When_StartingImpersonation_Then_CreatesSessionAndAuditsStart()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectUserId,
            studentId,
            RecruiterId: null,
            [ImpersonationSecurityConstants.StudentRole]));
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Admin(adminId),
            subjectUserId,
            "Investigating ticket SUP-202");

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value!.ActorId.Should().Be(adminId);
        result.Value.SubjectId.Should().Be(subjectUserId);
        result.Value.IsReadOnly.Should().BeTrue();
        result.Value.Status.Should().Be(ImpersonationSessionStatus.Active);
        result.Value.ExpiresAtUtc.Should().Be(NowUtc.AddMinutes(15));
        harness.SessionStore.Sessions.Should().ContainSingle();
        harness.AuditStore.Records.Should().ContainSingle(record =>
            record.ActorId == adminId &&
            record.SubjectId == subjectUserId &&
            record.ImpersonationSessionId == result.Value.SessionId &&
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
    }

    [Fact]
    public async Task Given_AdminTarget_When_StartingImpersonation_Then_ReturnsForbiddenAndRecordsAuditDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var actorAdminId = Guid.NewGuid();
        var targetAdminId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            targetAdminId,
            StudentId: null,
            RecruiterId: null,
            [ImpersonationSecurityConstants.AdminRole]));
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Admin(actorAdminId),
            targetAdminId,
            "Investigating ticket SUP-203");

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        harness.SessionStore.Sessions.Should().BeEmpty();
        harness.AuditStore.Records.Should().ContainSingle(record =>
            record.ActorId == actorAdminId &&
            record.SubjectId == targetAdminId &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_ActiveSessionAlreadyExists_When_StartingSecondSession_Then_DeniesNestedImpersonation()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var firstSubjectId = Guid.NewGuid();
        var secondSubjectId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            firstSubjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            secondSubjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        await harness.Handler.HandleAsync(
            new StartImpersonationCommand(admin, firstSubjectId, "Ticket SUP-204 first"));

        // Act
        var secondResult = await harness.Handler.HandleAsync(
            new StartImpersonationCommand(admin, secondSubjectId, "Ticket SUP-204 second"));

        // Assert
        secondResult.Status.Should().Be(ResultStatus.Forbidden);
        harness.SessionStore.Sessions.Should().ContainSingle();
        harness.AuditStore.Records.Should().Contain(record =>
            record.ActorId == adminId &&
            record.SubjectId == secondSubjectId &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("Nested impersonation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Given_SpoofedHeader_When_StartingImpersonation_Then_ReturnsForbiddenAndRecordsHeaderSpoofingDenial()
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Admin(adminId),
            subjectId,
            "Support ticket SUP-205",
            SpoofedHeaderName: "X-Actor-Id");

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        harness.SessionStore.Sessions.Should().BeEmpty();
        harness.AuditStore.Records.Should().ContainSingle(record =>
            record.Action == ImpersonationAuditActions.HeaderSpoofingDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad")]
    public async Task Given_InvalidReason_When_StartingImpersonation_Then_ReturnsValidationAndAuditsDenial(
        string? reason)
    {
        // Arrange
        var harness = CreateHarness();
        var adminId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        harness.SubjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Admin(adminId),
            subjectId,
            reason);

        // Act
        var result = await harness.Handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        harness.SessionStore.Sessions.Should().BeEmpty();
        harness.AuditStore.Records.Should().ContainSingle(record =>
            record.ActorId == adminId &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_AuditStoreFailure_When_StartingImpersonation_Then_ReturnsServiceUnavailableAndLeavesNoOrphanSession()
    {
        // Arrange
        var timeProvider = new ControllableTimeProvider(NowUtc);
        var failingAuditStore = new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionStart);
        var sessionStore = new InMemoryImpersonationSessionStore(failingAuditStore);
        var subjectDirectory = new FakeImpersonationSubjectDirectory();
        var adminId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        subjectDirectory.Seed(new ImpersonationSubjectInfo(
            subjectId,
            Guid.NewGuid(),
            null,
            [ImpersonationSecurityConstants.StudentRole]));
        var validator = new ImpersonationSessionValidator(
            new ClaimsPrincipalImpersonationActorGuard(),
            sessionStore,
            failingAuditStore,
            timeProvider);
        var handler = new StartImpersonationHandler(
            validator,
            sessionStore,
            failingAuditStore,
            subjectDirectory,
            new FakeOpaqueSessionIdGenerator(),
            timeProvider,
            Options.Create(new ImpersonationOptions()),
            NullLogger<StartImpersonationHandler>.Instance);
        var command = new StartImpersonationCommand(
            ImpersonationPrincipalFactory.Admin(adminId),
            subjectId,
            "Support ticket SUP-206");

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.ServiceUnavailable);
        (await sessionStore.FindActiveByActorIdAsync(adminId)).Should().BeNull();
        failingAuditStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task Given_TwoSimultaneousStartRequestsForSameActor_When_UsingInMemoryStore_Then_ExactlyOneSucceeds()
    {
        // Arrange
        var timeProvider = new ControllableTimeProvider(NowUtc);
        var auditStore = new InMemoryImpersonationAuditStore();
        var sessionStore = new InMemoryImpersonationSessionStore(auditStore);
        var subjectDirectory = new FakeImpersonationSubjectDirectory();
        var adminId = Guid.NewGuid();
        var firstSubjectId = Guid.NewGuid();
        var secondSubjectId = Guid.NewGuid();
        subjectDirectory.Seed(new ImpersonationSubjectInfo(
            firstSubjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        subjectDirectory.Seed(new ImpersonationSubjectInfo(
            secondSubjectId, Guid.NewGuid(), null, [ImpersonationSecurityConstants.StudentRole]));
        var validator = new ImpersonationSessionValidator(
            new ClaimsPrincipalImpersonationActorGuard(),
            sessionStore,
            auditStore,
            timeProvider);
        var handler = new StartImpersonationHandler(
            validator,
            sessionStore,
            auditStore,
            subjectDirectory,
            new CryptoOpaqueSessionIdGenerator(),
            timeProvider,
            Options.Create(new ImpersonationOptions()),
            NullLogger<StartImpersonationHandler>.Instance);
        var admin = ImpersonationPrincipalFactory.Admin(adminId);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var firstTask = Task.Run(async () =>
        {
            await gate.Task;
            return await handler.HandleAsync(
                new StartImpersonationCommand(admin, firstSubjectId, "Concurrent ticket A"));
        });
        var secondTask = Task.Run(async () =>
        {
            await gate.Task;
            return await handler.HandleAsync(
                new StartImpersonationCommand(admin, secondSubjectId, "Concurrent ticket B"));
        });
        gate.SetResult();
        var results = await Task.WhenAll(firstTask, secondTask);

        // Assert
        results.Count(result => result.Status == ResultStatus.Success).Should().Be(1);
        results.Count(result => result.Status == ResultStatus.Forbidden).Should().Be(1);
        (await sessionStore.FindActiveByActorIdAsync(adminId)).Should().NotBeNull();
        var audits = await auditStore.GetByActorIdAsync(adminId);
        audits.Count(record =>
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Allowed).Should().Be(1);
        audits.Count(record =>
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Denied).Should().Be(1);
    }

    private static Harness CreateHarness()
    {
        var timeProvider = new ControllableTimeProvider(NowUtc);
        var auditStore = new FakeImpersonationAuditStore();
        var sessionStore = new FakeImpersonationSessionStore(auditStore);
        var subjectDirectory = new FakeImpersonationSubjectDirectory();
        var validator = new ImpersonationSessionValidator(
            new ClaimsPrincipalImpersonationActorGuard(),
            sessionStore,
            auditStore,
            timeProvider);

        var handler = new StartImpersonationHandler(
            validator,
            sessionStore,
            auditStore,
            subjectDirectory,
            new FakeOpaqueSessionIdGenerator(),
            timeProvider,
            Options.Create(new ImpersonationOptions()),
            NullLogger<StartImpersonationHandler>.Instance);

        return new Harness(handler, sessionStore, auditStore, subjectDirectory, timeProvider);
    }

    private sealed record Harness(
        StartImpersonationHandler Handler,
        FakeImpersonationSessionStore SessionStore,
        FakeImpersonationAuditStore AuditStore,
        FakeImpersonationSubjectDirectory SubjectDirectory,
        ControllableTimeProvider TimeProvider);
}
