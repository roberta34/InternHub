using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using FluentAssertions;
using InternHub.Api.Features.Auth.GetCurrentUser;
using InternHub.Api.Features.InternshipCandidacies.CreateInternshipCandidacy;
using InternHub.Api.Features.InternshipCandidacies.DecideInternshipCandidacy;
using InternHub.Api.Features.Offers.UpdateOffer;
using InternHub.Api.Features.Students.UpdateStudent;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Features.SupportImpersonation.StopImpersonation;
using InternHub.Tests.Unit.Impersonation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Tests.Integration.Impersonation;

[Collection("Integration")]
public sealed class SupportImpersonationEndpointTests
{
    [Fact]
    public async Task Given_UnauthenticatedUser_When_CallingImpersonationEndpoints_Then_ReturnsUnauthorizedAndCreatesNoSession()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var student = await host.SeedStudentAsync("Alice Student", "alice-unauth@example.test");
        using var client = host.CreateClient();

        // Act
        using var startResponse = await client.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, "Support ticket SUP-1001"));
        using var currentResponse = await client.GetAsync("/api/v1/support/impersonation/sessions/current");

        // Assert
        startResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        currentResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Given_AuthenticatedStudentAndRecruiter_When_StartingImpersonation_Then_ReturnsForbiddenAndRecordsAuditDenials()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var student = await host.SeedStudentAsync("Bob Student", "bob-nonadmin@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-nonadmin@example.test");
        using var studentClient = await host.CreateAuthenticatedClientAsync(student.Email);
        using var recruiterClient = await host.CreateAuthenticatedClientAsync(recruiter.Email);

        // Act
        using var studentResponse = await studentClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, "Support ticket SUP-1002"));
        using var recruiterResponse = await recruiterClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, "Support ticket SUP-1003"));

        // Assert
        studentResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        recruiterResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ActorId == student.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
        audits.Should().Contain(record =>
            record.ActorId == recruiter.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_AuthorizedAdminBearerToken_When_CreatingAndRetrievingSession_Then_PersistsSessionAndSeparatesActorFromSubject()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-create@example.test");
        var student = await host.SeedStudentAsync("Clara Student", "clara-create@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);

        // Act
        using var startResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, "Investigating ticket SUP-1004", DurationMinutes: 20));
        var started = await startResponse.Content.ReadFromJsonAsync<StartImpersonationResponse>();

        using var currentResponse = await adminClient.GetAsync("/api/v1/support/impersonation/sessions/current");
        var current = await currentResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        using var byIdResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started!.OpaqueSessionId}");
        var byId = await byIdResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        using var meResponse = await adminClient.GetAsync("/api/v1/auth/me");
        var me = await meResponse.Content.ReadFromJsonAsync<GetCurrentUserResponse>();

        // Assert
        startResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        startResponse.Headers.Location!.ToString().Should().Be(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}");
        started.ActorId.Should().Be(admin.UserId);
        started.SubjectId.Should().Be(student.UserId);
        started.OpaqueSessionId.Length.Should().BeGreaterThanOrEqualTo(40);
        started.IsReadOnly.Should().BeTrue();
        started.Status.Should().Be(ImpersonationSessionStatus.Active);

        currentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        current!.SessionId.Should().Be(started.SessionId);
        byIdResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        byId!.SessionId.Should().Be(started.SessionId);

        meResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        me!.AccountId.Should().Be(admin.UserId);
        me.Role.Should().Be(ImpersonationSecurityConstants.AdminRole);
        me.StudentId.Should().BeNull();

        (await host.ReadSessionsAsync()).Should().ContainSingle(session =>
            session.Id == started.SessionId &&
            session.ActorId == admin.UserId &&
            session.SubjectId == student.UserId);
    }

    [Fact]
    public async Task Given_ActiveSession_When_AdminStopsSession_Then_MarksStoppedPreventsReuseAndRecordsAudit()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-stop@example.test");
        var student = await host.SeedStudentAsync("Dan Student", "dan-stop@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-1005");

        // Act
        using var stopResponse = await adminClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);
        var stopped = await stopResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        using var reuseReadResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var secondStopResponse = await adminClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);

        // Assert
        stopResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        stopped!.Status.Should().Be(ImpersonationSessionStatus.Stopped);
        stopped.EndedAtUtc.Should().NotBeNull();
        reuseReadResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        secondStopResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SessionStop &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_ExpiredSession_When_AdminAttemptsRead_Then_TransitionsToExpiredDeniesAccessAndAudits()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-expire@example.test");
        var student = await host.SeedStudentAsync("Eva Student", "eva-expire@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-1006", durationMinutes: 10);
        host.Clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        using var readResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var currentResponse = await adminClient.GetAsync("/api/v1/support/impersonation/sessions/current");

        // Assert
        readResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        currentResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var persistedSession = (await host.ReadSessionsAsync()).Single();
        persistedSession.Status.Should().Be(ImpersonationSessionStatus.Expired);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SessionExpire &&
            record.Outcome == ImpersonationAuditOutcome.Expired);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_RevokedSession_When_AdminAttemptsRead_Then_DeniesAccessAndAuditsRevocationAndDenial()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-revoke@example.test");
        var student = await host.SeedStudentAsync("Frank Student", "frank-revoke@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-1007");

        // Act
        using var revokeResponse = await adminClient.PostAsJsonAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/revoke",
            new RevokeImpersonationRequest("Suspected unauthorized exposure"));
        var revoked = await revokeResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        using var reuseReadResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");

        // Assert
        revokeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        revoked!.Status.Should().Be(ImpersonationSessionStatus.Revoked);
        revoked.RevocationReason.Should().Be("Suspected unauthorized exposure");
        reuseReadResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SessionRevoke &&
            record.Outcome == ImpersonationAuditOutcome.Revoked);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_ActiveSession_When_ExecutingAllowlistedReads_Then_ReturnsSubjectDataAndAuditsAllowedReads()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-read@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-read@example.test");
        var student = await host.SeedStudentAsync("Grace Student", "grace-read@example.test");
        await host.SeedOfferAndCandidacyAsync(student.StudentId!.Value, recruiter.RecruiterId!.Value, "Cloud Intern", "Fabrikam");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-1008");

        // Act
        using var profileResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        var profile = await profileResponse.Content.ReadFromJsonAsync<ImpersonatedStudentProfileResponse>();

        using var candidaciesResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-candidacies");
        var candidacies = await candidaciesResponse.Content.ReadFromJsonAsync<ImpersonatedStudentCandidaciesResponse>();

        // Assert
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        profile!.ActorId.Should().Be(admin.UserId);
        profile.SubjectId.Should().Be(student.UserId);
        profile.StudentId.Should().Be(student.StudentId.Value);
        profile.FullName.Should().Be("Grace Student");
        profile.IsReadOnlyImpersonation.Should().BeTrue();

        candidaciesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        candidacies!.ActorId.Should().Be(admin.UserId);
        candidacies.SubjectId.Should().Be(student.UserId);
        candidacies.Candidacies.Should().ContainSingle(item => item.OfferTitle == "Cloud Intern");

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentCandidacies &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
    }

    [Fact]
    public async Task Given_ActiveSession_When_AttemptingWriteOperations_Then_ForbidsSupportWritesAndNeverGrantsSubjectOrRecruiterWritePermissions()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-write@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-write@example.test");
        var student = await host.SeedStudentAsync("Henry Student", "henry-write@example.test");
        var (offerId, candidacyId) = await host.SeedOfferAndCandidacyAsync(
            student.StudentId!.Value,
            recruiter.RecruiterId!.Value);
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-1009");

        // Act
        using var supportProfileWriteResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile",
            new { fullName = "Tampered Name" });
        using var supportCandidacyWriteResponse = await adminClient.PostAsJsonAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-candidacies",
            new { offerId });
        using var withdrawAsStudentResponse = await adminClient.PostAsync(
            $"/api/v1/candidacies/{candidacyId}/withdraw",
            content: null);
        using var deleteAiHistoryAsStudentResponse = await adminClient.DeleteAsync(
            "/api/v1/ai-history");
        using var decideCandidacyResponse = await adminClient.PostAsJsonAsync(
            $"/api/v1/candidacies/{candidacyId}/decision",
            new DecideInternshipCandidacyRequest("Accept"));
        using var updateOfferResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/offers/{offerId}",
            new UpdateOfferRequest("Hacked", "Hacked", "None", DateTime.UtcNow.AddDays(5), 1, 0));

        // Assert
        supportProfileWriteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        supportCandidacyWriteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        withdrawAsStudentResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        deleteAiHistoryAsStudentResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        decideCandidacyResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        updateOfferResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Count(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.WriteOperationDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied).Should().Be(6);
    }

    [Fact]
    public async Task Given_ActiveImpersonationSession_When_AdminCallsPutStudent_Then_ReturnsForbiddenPreservesStudentAndAuditsDenial()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-put-student@example.test");
        var student = await host.SeedStudentAsync("Original Student Name", "student-put@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2001");

        // Act
        using var response = await adminClient.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("Tampered Student Name", "tampered@example.test"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var persistedStudent = await host.ReadStudentAsync(student.StudentId!.Value);
        persistedStudent.Should().NotBeNull();
        persistedStudent!.FullName.Should().Be("Original Student Name");
        persistedStudent.Email.Should().Be("student-put@example.test");

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ActorId == admin.UserId &&
            record.SubjectId == student.UserId &&
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.WriteOperationDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("PUT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_ActiveImpersonationSession_When_AdminCallsPostCandidacy_Then_ReturnsForbiddenPreservesDatabaseAndAuditsDenial()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-post-candidacy@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-post-candidacy@example.test");
        var student = await host.SeedStudentAsync("Candidacy Student", "student-cand@example.test");
        var offerId = await host.SeedOfferAsync(recruiter.RecruiterId!.Value);
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2002");

        // Act
        using var response = await adminClient.PostAsJsonAsync(
            "/api/v1/candidacies",
            new CreateInternshipCandidacyRequest(student.StudentId!.Value, offerId));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.CountCandidaciesAsync()).Should().Be(0);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ActorId == admin.UserId &&
            record.SubjectId == student.UserId &&
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.WriteOperationDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("POST", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_NoActiveImpersonationOrStoppedSession_When_CallingPutStudentAndPostCandidacy_Then_NormalBehaviorRemainsUnchanged()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-normal-writes@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-normal-writes@example.test");
        var student = await host.SeedStudentAsync("Before Normal Update", "student-normal@example.test");
        var offerId = await host.SeedOfferAsync(recruiter.RecruiterId!.Value);
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);

        // Start and stop an impersonation session first to prove stopping restores normal behavior.
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2003");
        using var stopResponse = await adminClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);
        stopResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        // Act
        using var updateStudentResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("After Normal Update", "student-normal-updated@example.test"));
        using var createCandidacyResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/candidacies",
            new CreateInternshipCandidacyRequest(student.StudentId!.Value, offerId));

        // Assert
        updateStudentResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        createCandidacyResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var persistedStudent = await host.ReadStudentAsync(student.StudentId.Value);
        persistedStudent!.FullName.Should().Be("After Normal Update");
        (await host.CountCandidaciesAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Given_ExpiredImpersonationSession_When_AdminCallsPutStudent_Then_TransitionsExpiredAndAllowsNormalWrite()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-expired-write@example.test");
        var student = await host.SeedStudentAsync("Before Expiry Update", "student-expiry@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2004", durationMinutes: 5);
        host.Clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        using var response = await adminClient.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("After Expiry Update", "student-expiry@example.test"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await host.ReadStudentAsync(student.StudentId!.Value))!.FullName.Should().Be("After Expiry Update");
        (await host.ReadSessionsAsync()).Single().Status.Should().Be(ImpersonationSessionStatus.Expired);
        (await host.ReadAuditRecordsAsync()).Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SessionExpire &&
            record.Outcome == ImpersonationAuditOutcome.Expired);
    }

    [Fact]
    public async Task Given_TwoSimultaneousHttpStartRequestsForSameActor_When_SentConcurrently_Then_ExactlyOneSucceeds()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(useFileBackedConcurrencyDb: true);
        var admin = await host.SeedAdminAsync("admin-concurrent@example.test");
        var studentA = await host.SeedStudentAsync("Concurrent Student A", "conc-a@example.test");
        var studentB = await host.SeedStudentAsync("Concurrent Student B", "conc-b@example.test");
        using var clientA = await host.CreateAuthenticatedClientAsync(admin.Email);
        using var clientB = await host.CreateAuthenticatedClientAsync(admin.Email);
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var taskA = Task.Run(async () =>
        {
            await startGate.Task;
            return await clientA.PostAsJsonAsync(
                "/api/v1/support/impersonation/sessions",
                new StartImpersonationRequest(studentA.UserId, "Concurrent ticket SUP-2005 A"));
        });
        var taskB = Task.Run(async () =>
        {
            await startGate.Task;
            return await clientB.PostAsJsonAsync(
                "/api/v1/support/impersonation/sessions",
                new StartImpersonationRequest(studentB.UserId, "Concurrent ticket SUP-2005 B"));
        });
        startGate.SetResult();
        var responses = await Task.WhenAll(taskA, taskB);
        var statusCodes = responses.Select(response => response.StatusCode).ToArray();
        responses[0].Dispose();
        responses[1].Dispose();

        // Assert
        statusCodes.Count(code => code == HttpStatusCode.Created).Should().Be(1);
        statusCodes.Count(code => code == HttpStatusCode.Forbidden).Should().Be(1);

        var persistedSessions = await host.ReadSessionsAsync();
        persistedSessions.Should().ContainSingle(session =>
            session.ActorId == admin.UserId &&
            session.Status == ImpersonationSessionStatus.Active);
    }

    [Fact]
    public async Task Given_FailingAuditStore_When_StartingImpersonationViaHttp_Then_ReturnsServiceUnavailableAndLeavesNoOrphanSession()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(
            configureExtraServices: services =>
            {
                services.RemoveAll<IImpersonationAuditStore>();
                services.AddSingleton<IImpersonationAuditStore>(
                    new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionStart));
            });
        var admin = await host.SeedAdminAsync("admin-audit-fail@example.test");
        var student = await host.SeedStudentAsync("Audit Fail Student", "audit-fail@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);

        // Act
        using var response = await adminClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, "Support ticket SUP-2006"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Given_FailingAuditStoreOnStop_When_StoppingSessionViaHttp_Then_ReturnsServiceUnavailableAndKeepsSessionActive()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(
            configureExtraServices: services =>
            {
                services.RemoveAll<IImpersonationAuditStore>();
                services.AddSingleton<IImpersonationAuditStore>(
                    new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionStop));
            });
        var admin = await host.SeedAdminAsync("admin-stop-audit-fail@example.test");
        var student = await host.SeedStudentAsync("Stop Fail Student", "stop-fail@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2007");

        // Act
        using var response = await adminClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await host.ReadSessionsAsync()).Single().Status.Should().Be(ImpersonationSessionStatus.Active);
    }

    [Fact]
    public async Task Given_FailingAuditStoreOnRevoke_When_RevokingSessionViaHttp_Then_ReturnsServiceUnavailableAndKeepsSessionActive()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(
            configureExtraServices: services =>
            {
                services.RemoveAll<IImpersonationAuditStore>();
                services.AddSingleton<IImpersonationAuditStore>(
                    new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionRevoke));
            });
        var admin = await host.SeedAdminAsync("admin-revoke-audit-fail@example.test");
        var student = await host.SeedStudentAsync("Revoke Fail Student", "revoke-fail@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2008");

        // Act
        using var response = await adminClient.PostAsJsonAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/revoke",
            new RevokeImpersonationRequest("Security incident"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var session = (await host.ReadSessionsAsync()).Single();
        session.Status.Should().Be(ImpersonationSessionStatus.Active);
        session.RevocationReason.Should().BeNull();
    }

    [Fact]
    public async Task Given_FailingAuditStoreOnExpire_When_AccessingExpiredSessionOrWriting_Then_ReturnsServiceUnavailableWithoutSilentExpiryOrWrite()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(
            configureExtraServices: services =>
            {
                services.RemoveAll<IImpersonationAuditStore>();
                services.AddSingleton<IImpersonationAuditStore>(
                    new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionExpire));
            });
        var admin = await host.SeedAdminAsync("admin-expire-audit-fail@example.test");
        var student = await host.SeedStudentAsync("Expire Fail Student", "expire-fail@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2009", durationMinutes: 5);
        host.Clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        using var readResponse = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var writeResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("Blocked During Unaudited Expiry", "blocked@example.test"));

        // Assert
        readResponse.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        writeResponse.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await host.ReadStudentAsync(student.StudentId!.Value))!.FullName.Should().Be("Expire Fail Student");
        (await host.ReadSessionsAsync()).Single().Status.Should().Be(ImpersonationSessionStatus.Active);
    }

    [Fact]
    public async Task Given_FailingAuditStoreOnWriteDenial_When_AdminAttemptsWritesDuringImpersonation_Then_ReturnsServiceUnavailableAndNeverExecutesWrites()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(
            configureExtraServices: services =>
            {
                services.RemoveAll<IImpersonationAuditStore>();
                services.AddSingleton<IImpersonationAuditStore>(
                    new FailingImpersonationAuditStore(ImpersonationAuditActions.WriteOperationDenied));
            });
        var admin = await host.SeedAdminAsync("admin-write-audit-fail@example.test");
        var recruiter = await host.SeedRecruiterAsync("recruiter-write-audit-fail@example.test");
        var student = await host.SeedStudentAsync("Protected Student", "protected@example.test");
        var offerId = await host.SeedOfferAsync(recruiter.RecruiterId!.Value);
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, student.UserId, "Support ticket SUP-2010");

        // Act
        using var putStudentResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("Should Never Persist", "never@example.test"));
        using var postCandidacyResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/candidacies",
            new CreateInternshipCandidacyRequest(student.StudentId!.Value, offerId));
        using var supportWriteResponse = await adminClient.PutAsJsonAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile",
            new { fullName = "Never Allowed" });

        // Assert
        putStudentResponse.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        postCandidacyResponse.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        supportWriteResponse.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);

        (await host.ReadStudentAsync(student.StudentId.Value))!.FullName.Should().Be("Protected Student");
        (await host.CountCandidaciesAsync()).Should().Be(0);

        var applicationLogs = string.Join(
            "\n",
            host.Logs.Entries
                .Where(entry => entry.Category.StartsWith("InternHub.Api", StringComparison.Ordinal))
                .Select(entry => entry.Message));
        applicationLogs.Should().NotContain(started.OpaqueSessionId);
        applicationLogs.Should().NotContain(ImpersonationIntegrationHost.DefaultPassword);
        applicationLogs.Should().NotContain(student.Email);
    }

    [Fact]
    public async Task Given_TwoDifferentAdmins_When_StartingImpersonationConcurrentlyViaHttp_Then_BothSucceedWithIsolation()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost(useFileBackedConcurrencyDb: true);
        var adminA = await host.SeedAdminAsync("admin-diff-a@example.test");
        var adminB = await host.SeedAdminAsync("admin-diff-b@example.test");
        var studentA = await host.SeedStudentAsync("Student Diff A", "diff-a@example.test");
        var studentB = await host.SeedStudentAsync("Student Diff B", "diff-b@example.test");
        using var clientA = await host.CreateAuthenticatedClientAsync(adminA.Email);
        using var clientB = await host.CreateAuthenticatedClientAsync(adminB.Email);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var taskA = Task.Run(async () =>
        {
            await gate.Task;
            return await clientA.PostAsJsonAsync(
                "/api/v1/support/impersonation/sessions",
                new StartImpersonationRequest(studentA.UserId, "Support ticket SUP-2011 A"));
        });
        var taskB = Task.Run(async () =>
        {
            await gate.Task;
            return await clientB.PostAsJsonAsync(
                "/api/v1/support/impersonation/sessions",
                new StartImpersonationRequest(studentB.UserId, "Support ticket SUP-2011 B"));
        });
        gate.SetResult();
        var responses = await Task.WhenAll(taskA, taskB);
        var statusA = responses[0].StatusCode;
        var statusB = responses[1].StatusCode;
        responses[0].Dispose();
        responses[1].Dispose();

        // Assert
        statusA.Should().Be(HttpStatusCode.Created);
        statusB.Should().Be(HttpStatusCode.Created);
        var sessions = await host.ReadSessionsAsync();
        sessions.Should().HaveCount(2);
        sessions.Should().Contain(session => session.ActorId == adminA.UserId && session.SubjectId == studentA.UserId);
        sessions.Should().Contain(session => session.ActorId == adminB.UserId && session.SubjectId == studentB.UserId);
    }

    [Fact]
    public async Task Given_FileBackedSqlitePersistence_When_ApplicationRestarts_Then_ActiveSessionReadOnlyEnforcementAndAuditPersist()
    {
        // Arrange
        using var sharedFiles = new SharedSqliteFiles();
        var startTimeUtc = new DateTime(2027, 6, 10, 9, 0, 0, DateTimeKind.Utc);
        Guid studentId;
        string adminEmail;
        StartImpersonationResponse started;

        using (var firstHost = new ImpersonationIntegrationHost(
                   initialUtc: startTimeUtc,
                   externalMainConnectionString: sharedFiles.MainConnectionString,
                   externalImpersonationConnectionString: sharedFiles.ImpersonationConnectionString))
        {
            var admin = await firstHost.SeedAdminAsync("admin-restart@example.test");
            var student = await firstHost.SeedStudentAsync("Persistent Student", "persist-student@example.test");
            adminEmail = admin.Email;
            studentId = student.StudentId!.Value;
            using var firstClient = await firstHost.CreateAuthenticatedClientAsync(adminEmail);
            started = await StartSessionAsync(firstClient, student.UserId, "Support ticket SUP-2012");
        }

        // Act — boot a brand-new host instance against the same SQLite files (simulated restart)
        using var restartedHost = new ImpersonationIntegrationHost(
            initialUtc: startTimeUtc.AddMinutes(3),
            externalMainConnectionString: sharedFiles.MainConnectionString,
            externalImpersonationConnectionString: sharedFiles.ImpersonationConnectionString);
        using var restartedClient = await restartedHost.CreateAuthenticatedClientAsync(adminEmail);

        using var currentResponse = await restartedClient.GetAsync("/api/v1/support/impersonation/sessions/current");
        var current = await currentResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        using var profileResponse = await restartedClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        var profile = await profileResponse.Content.ReadFromJsonAsync<ImpersonatedStudentProfileResponse>();

        using var blockedWriteResponse = await restartedClient.PutAsJsonAsync(
            $"/api/v1/students/{studentId}",
            new UpdateStudentRequest("Blocked After Restart", "blocked-restart@example.test"));

        // Assert
        currentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        current!.SessionId.Should().Be(started.SessionId);
        profileResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        profile!.FullName.Should().Be("Persistent Student");
        blockedWriteResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await restartedHost.ReadStudentAsync(studentId))!.FullName.Should().Be("Persistent Student");

        var audits = await restartedHost.ReadAuditRecordsAsync();
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.SupportReadStudentProfile &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
        audits.Should().Contain(record =>
            record.ImpersonationSessionId == started.SessionId &&
            record.Action == ImpersonationAuditActions.WriteOperationDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_TwoHostInstancesSharingSqlite_When_SessionManagedAcrossInstances_Then_StateAndReadOnlyEnforcementStayConsistent()
    {
        // Arrange
        using var sharedFiles = new SharedSqliteFiles();
        var nowUtc = new DateTime(2027, 6, 11, 10, 0, 0, DateTimeKind.Utc);
        using var hostA = new ImpersonationIntegrationHost(
            initialUtc: nowUtc,
            externalMainConnectionString: sharedFiles.MainConnectionString,
            externalImpersonationConnectionString: sharedFiles.ImpersonationConnectionString);
        var admin = await hostA.SeedAdminAsync("admin-multi@example.test");
        var student = await hostA.SeedStudentAsync("Multi Instance Student", "multi-student@example.test");

        using var hostB = new ImpersonationIntegrationHost(
            initialUtc: nowUtc,
            externalMainConnectionString: sharedFiles.MainConnectionString,
            externalImpersonationConnectionString: sharedFiles.ImpersonationConnectionString);

        using var clientA = await hostA.CreateAuthenticatedClientAsync(admin.Email);
        using var clientB = await hostB.CreateAuthenticatedClientAsync(admin.Email);

        // Act
        var startedOnHostA = await StartSessionAsync(clientA, student.UserId, "Support ticket SUP-2013");

        using var writeBlockedOnHostB = await clientB.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("Blocked On Host B", "blocked-b@example.test"));
        using var profileOnHostB = await clientB.GetAsync(
            $"/api/v1/support/impersonation/sessions/{startedOnHostA.OpaqueSessionId}/student-profile");
        using var stopOnHostB = await clientB.PostAsync(
            $"/api/v1/support/impersonation/sessions/{startedOnHostA.OpaqueSessionId}/stop",
            content: null);

        using var statusOnHostA = await clientA.GetAsync(
            $"/api/v1/support/impersonation/sessions/{startedOnHostA.OpaqueSessionId}");
        var statusBodyA = await statusOnHostA.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();
        using var normalWriteOnHostA = await clientA.PutAsJsonAsync(
            $"/api/v1/students/{student.StudentId}",
            new UpdateStudentRequest("Updated After Stop On Host A", "multi-student@example.test"));

        // Assert
        writeBlockedOnHostB.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        profileOnHostB.StatusCode.Should().Be(HttpStatusCode.OK);
        stopOnHostB.StatusCode.Should().Be(HttpStatusCode.OK);
        statusOnHostA.StatusCode.Should().Be(HttpStatusCode.OK);
        statusBodyA!.Status.Should().Be(ImpersonationSessionStatus.Stopped);
        normalWriteOnHostA.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await hostA.ReadStudentAsync(student.StudentId!.Value))!.FullName.Should().Be("Updated After Stop On Host A");
    }

    private sealed class SharedSqliteFiles : IDisposable
    {
        private readonly string _directory = Path.Combine(
            Path.GetTempPath(),
            $"internhub-impersonation-shared-{Guid.NewGuid():N}");

        public SharedSqliteFiles()
        {
            Directory.CreateDirectory(_directory);
            MainPath = Path.Combine(_directory, "main.db");
            ImpersonationPath = Path.Combine(_directory, "impersonation.db");
        }

        public string MainPath { get; }

        public string ImpersonationPath { get; }

        public string MainConnectionString => $"Data Source={MainPath};Default Timeout=2;Pooling=False";

        public string ImpersonationConnectionString => $"Data Source={ImpersonationPath};Default Timeout=2;Pooling=False";

        public void Dispose()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Given_SpoofedIdentityHeaders_When_CallingImpersonationOrAuthEndpoints_Then_RejectsSpoofingAndNeverSwitchesIdentity()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var adminA = await host.SeedAdminAsync("admin-spoof-a@example.test");
        var adminB = await host.SeedAdminAsync("admin-spoof-b@example.test");
        var student = await host.SeedStudentAsync("Iris Student", "iris-spoof@example.test");
        using var adminAClient = await host.CreateAuthenticatedClientAsync(adminA.Email);

        // Act
        using var spoofedStartRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/support/impersonation/sessions")
        {
            Content = JsonContent.Create(new StartImpersonationRequest(student.UserId, "Support ticket SUP-1010"))
        };
        spoofedStartRequest.Headers.Add("X-Actor-Id", adminB.UserId.ToString("D"));
        using var spoofedStartResponse = await adminAClient.SendAsync(spoofedStartRequest);

        using var spoofedMeRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        spoofedMeRequest.Headers.Add("X-Impersonate-User", student.UserId.ToString("D"));
        using var spoofedMeResponse = await adminAClient.SendAsync(spoofedMeRequest);
        var me = await spoofedMeResponse.Content.ReadFromJsonAsync<GetCurrentUserResponse>();

        // Assert
        spoofedStartResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
        (await host.ReadAuditRecordsAsync()).Should().ContainSingle(record =>
            record.ActorId == adminA.UserId &&
            record.Action == ImpersonationAuditActions.HeaderSpoofingDenied &&
            record.Outcome == ImpersonationAuditOutcome.Denied);

        spoofedMeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        me!.AccountId.Should().Be(adminA.UserId);
        me.Role.Should().Be(ImpersonationSecurityConstants.AdminRole);
    }

    [Fact]
    public async Task Given_StolenOpaqueSessionId_When_PresentedByAnonymousStudentOrAnotherAdmin_Then_BlocksHijackingAndCrossActorAccess()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var adminA = await host.SeedAdminAsync("admin-owner@example.test");
        var adminB = await host.SeedAdminAsync("admin-attacker@example.test");
        var student = await host.SeedStudentAsync("Jack Student", "jack-hijack@example.test");
        using var adminAClient = await host.CreateAuthenticatedClientAsync(adminA.Email);
        using var adminBClient = await host.CreateAuthenticatedClientAsync(adminB.Email);
        using var studentClient = await host.CreateAuthenticatedClientAsync(student.Email);
        using var anonymousClient = host.CreateClient();
        var started = await StartSessionAsync(adminAClient, student.UserId, "Support ticket SUP-1011");

        // Act
        using var anonRead = await anonymousClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var studentRead = await studentClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var adminBRead = await adminBClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var adminBStatus = await adminBClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}");
        using var adminBStop = await adminBClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);

        // Assert
        anonRead.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        studentRead.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        adminBRead.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        adminBStatus.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        adminBStop.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var session = (await host.ReadSessionsAsync()).Single();
        session.Status.Should().Be(ImpersonationSessionStatus.Active);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Count(record =>
            record.ActorId == adminB.UserId &&
            record.ImpersonationSessionId == started.SessionId &&
            record.Outcome == ImpersonationAuditOutcome.Denied).Should().Be(3);
    }

    [Fact]
    public async Task Given_SessionBoundToSubjectA_When_AccessingSubjectBProfileOrSubjectBAccessesSession_Then_DeniesCrossSubjectAccess()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-xsubject@example.test");
        var studentA = await host.SeedStudentAsync("Student Alpha", "alpha-xs@example.test");
        var studentB = await host.SeedStudentAsync("Student Beta", "beta-xs@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        using var studentBClient = await host.CreateAuthenticatedClientAsync(studentB.Email);
        var started = await StartSessionAsync(adminClient, studentA.UserId, "Support ticket SUP-1012");

        // Act
        using var adminReadOtherStudent = await adminClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/students/{studentB.StudentId}/profile");
        using var studentBReadSession = await studentBClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}");

        // Assert
        adminReadOtherStudent.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        studentBReadSession.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.ReadAuditRecordsAsync()).Should().Contain(record =>
            record.ActorId == admin.UserId &&
            record.SubjectId == studentA.UserId &&
            record.ImpersonationSessionId == started.SessionId &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("Cross-subject", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Given_ActiveSession_When_AdminStartsSecondSessionOrCarriesImpersonationClaim_Then_ForbidsNestedImpersonation()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-nested@example.test");
        var studentA = await host.SeedStudentAsync("Student One", "nested-one@example.test");
        var studentB = await host.SeedStudentAsync("Student Two", "nested-two@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);
        var started = await StartSessionAsync(adminClient, studentA.UserId, "Support ticket SUP-1013");

        using var claimHost = new ImpersonationIntegrationHost(
            overrideCallerClaims:
            [
                new Claim(ImpersonationSecurityConstants.SubjectClaimType, admin.UserId.ToString("D")),
                new Claim(ImpersonationSecurityConstants.RoleClaimType, ImpersonationSecurityConstants.AdminRole),
                new Claim("impersonation_session_id", started.OpaqueSessionId)
            ]);
        using var nestedClaimClient = claimHost.CreateClient();

        // Act
        using var secondSessionResponse = await adminClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(studentB.UserId, "Support ticket SUP-1014"));
        using var nestedClaimResponse = await nestedClaimClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(studentB.UserId, "Support ticket SUP-1015"));

        // Assert
        secondSessionResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        nestedClaimResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.ReadSessionsAsync()).Should().ContainSingle();
        (await host.ReadAuditRecordsAsync()).Should().Contain(record =>
            record.ActorId == admin.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("Nested impersonation", StringComparison.OrdinalIgnoreCase));
        (await claimHost.ReadAuditRecordsAsync()).Should().Contain(record =>
            record.ActorId == admin.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied &&
            record.Reason.Contains("Nested impersonation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Given_TwoAdminsImpersonatingDifferentStudents_When_ReadingSessionsAndProfiles_Then_EnforcesStrictUserIsolation()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var adminA = await host.SeedAdminAsync("admin-iso-a@example.test");
        var adminB = await host.SeedAdminAsync("admin-iso-b@example.test");
        var studentA = await host.SeedStudentAsync("Student Iso A", "iso-a@example.test");
        var studentB = await host.SeedStudentAsync("Student Iso B", "iso-b@example.test");
        using var clientA = await host.CreateAuthenticatedClientAsync(adminA.Email);
        using var clientB = await host.CreateAuthenticatedClientAsync(adminB.Email);
        var sessionA = await StartSessionAsync(clientA, studentA.UserId, "Ticket SUP-1016 A");
        var sessionB = await StartSessionAsync(clientB, studentB.UserId, "Ticket SUP-1016 B");

        // Act
        using var profileAResponse = await clientA.GetAsync(
            $"/api/v1/support/impersonation/sessions/{sessionA.OpaqueSessionId}/student-profile");
        var profileA = await profileAResponse.Content.ReadFromJsonAsync<ImpersonatedStudentProfileResponse>();

        using var profileBResponse = await clientB.GetAsync(
            $"/api/v1/support/impersonation/sessions/{sessionB.OpaqueSessionId}/student-profile");
        var profileB = await profileBResponse.Content.ReadFromJsonAsync<ImpersonatedStudentProfileResponse>();

        using var currentAResponse = await clientA.GetAsync("/api/v1/support/impersonation/sessions/current");
        var currentA = await currentAResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        // Assert
        profileAResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        profileA!.StudentId.Should().Be(studentA.StudentId!.Value);
        profileA.FullName.Should().Be("Student Iso A");

        profileBResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        profileB!.StudentId.Should().Be(studentB.StudentId!.Value);
        profileB.FullName.Should().Be("Student Iso B");

        currentAResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        currentA!.SessionId.Should().Be(sessionA.SessionId);
        currentA.SubjectId.Should().Be(studentA.UserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("123")]
    [InlineData("Line1\nLine2")]
    public async Task Given_MissingOrInvalidReason_When_StartingImpersonation_Then_ReturnsBadRequestAndRecordsAuditDenial(
        string? reason)
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-reason@example.test");
        var student = await host.SeedStudentAsync("Liam Student", "liam-reason@example.test");
        using var adminClient = await host.CreateAuthenticatedClientAsync(admin.Email);

        // Act
        using var response = await adminClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(student.UserId, reason));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
        (await host.ReadAuditRecordsAsync()).Should().ContainSingle(record =>
            record.ActorId == admin.UserId &&
            record.SubjectId == student.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied);
    }

    [Fact]
    public async Task Given_AdminTargetOrSelfTarget_When_StartingImpersonation_Then_ReturnsForbiddenAndRecordsAuditDenials()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var adminA = await host.SeedAdminAsync("admin-target-a@example.test");
        var adminB = await host.SeedAdminAsync("admin-target-b@example.test");
        using var adminAClient = await host.CreateAuthenticatedClientAsync(adminA.Email);

        // Act
        using var targetOtherAdminResponse = await adminAClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(adminB.UserId, "Support ticket SUP-1017"));
        using var targetSelfResponse = await adminAClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(adminA.UserId, "Support ticket SUP-1018"));

        // Assert
        targetOtherAdminResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        targetSelfResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await host.ReadSessionsAsync()).Should().BeEmpty();
        (await host.ReadAuditRecordsAsync()).Count(record =>
            record.ActorId == adminA.UserId &&
            record.Outcome == ImpersonationAuditOutcome.Denied).Should().Be(2);
    }

    [Fact]
    public async Task Given_CompletedSessionLifecycle_When_InspectingAuditRecordsAndLogs_Then_ContainsNoSecretsOrBearerTokensAndCannotBeMutatedViaApi()
    {
        // Arrange
        using var host = new ImpersonationIntegrationHost();
        var admin = await host.SeedAdminAsync("admin-audit-safe@example.test");
        var student = await host.SeedStudentAsync("Maya Student", "maya-audit@example.test");
        using var rawClient = host.CreateClient();
        var bearerToken = await host.LoginAsync(rawClient, admin.Email);
        rawClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearerToken);

        // Act
        var started = await StartSessionAsync(rawClient, student.UserId, "Support ticket SUP-1019");
        using var readResponse = await rawClient.GetAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/student-profile");
        using var stopResponse = await rawClient.PostAsync(
            $"/api/v1/support/impersonation/sessions/{started.OpaqueSessionId}/stop",
            content: null);
        using var deleteAuditAttempt = await rawClient.DeleteAsync("/api/v1/support/impersonation/audit");

        // Assert
        readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        stopResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        deleteAuditAttempt.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var audits = await host.ReadAuditRecordsAsync();
        audits.Should().HaveCount(3);
        var serializedAudits = string.Join(" | ", audits.Select(record => $"{record.Action}:{record.Reason}"));
        serializedAudits.Should().NotContain(bearerToken);
        serializedAudits.Should().NotContain(ImpersonationIntegrationHost.DefaultPassword);
        serializedAudits.Should().NotContain(started.OpaqueSessionId);
        serializedAudits.Should().NotContain(student.Email);

        var allLogs = string.Join("\n", host.Logs.Entries.Select(entry => entry.Message));
        allLogs.Should().NotContain(bearerToken);
        allLogs.Should().NotContain(ImpersonationIntegrationHost.DefaultPassword);
        allLogs.Should().NotContain(student.Email);

        var applicationLogs = string.Join(
            "\n",
            host.Logs.Entries
                .Where(entry => entry.Category.StartsWith("InternHub.Api", StringComparison.Ordinal))
                .Select(entry => entry.Message));
        applicationLogs.Should().NotContain(bearerToken);
        applicationLogs.Should().NotContain(ImpersonationIntegrationHost.DefaultPassword);
        applicationLogs.Should().NotContain(started.OpaqueSessionId);
        applicationLogs.Should().NotContain(student.Email);
    }

    private static async Task<StartImpersonationResponse> StartSessionAsync(
        HttpClient adminClient,
        Guid subjectUserId,
        string reason,
        int? durationMinutes = null)
    {
        using var response = await adminClient.PostAsJsonAsync(
            "/api/v1/support/impersonation/sessions",
            new StartImpersonationRequest(subjectUserId, reason, durationMinutes));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var payload = await response.Content.ReadFromJsonAsync<StartImpersonationResponse>();
        payload.Should().NotBeNull();
        return payload!;
    }
}
