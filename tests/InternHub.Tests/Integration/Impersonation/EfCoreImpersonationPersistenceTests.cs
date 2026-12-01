using FluentAssertions;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Integration.Impersonation;

[Collection("Integration")]
public sealed class EfCoreImpersonationPersistenceTests
{
    private static readonly DateTime CreatedUtc = new(2027, 5, 1, 8, 30, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_ValidSessionAndAuditRecords_When_PersistedToSqlite_Then_ReloadsAccuratelyFromFreshContext()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ImpersonationSqliteDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var setup = new ImpersonationSqliteDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var opaqueId = new CryptoOpaqueSessionIdGenerator().Generate();
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            opaqueId,
            actorId,
            subjectId,
            studentId,
            "Investigating ticket SUP-700",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;

        var auditRecord = ImpersonationAuditRecord.Create(
            actorId,
            subjectId,
            session.Id,
            ImpersonationAuditActions.SessionStart,
            session.Reason,
            ImpersonationAuditOutcome.Allowed,
            CreatedUtc);

        // Act
        await using (var writer = new ImpersonationSqliteDbContext(options))
        {
            var sessionStore = new EfCoreImpersonationSessionStore(writer);
            var auditStore = new EfCoreImpersonationAuditStore(writer);
            await sessionStore.AddAsync(session);
            await auditStore.AppendAsync(auditRecord);
        }

        // Assert
        await using var reader = new ImpersonationSqliteDbContext(options);
        var loadedSession = await new EfCoreImpersonationSessionStore(reader).FindByOpaqueIdAsync(opaqueId);
        var loadedAudits = await new EfCoreImpersonationAuditStore(reader).GetBySessionIdAsync(session.Id);

        loadedSession.Should().NotBeNull();
        loadedSession!.Id.Should().Be(session.Id);
        loadedSession.ActorId.Should().Be(actorId);
        loadedSession.SubjectId.Should().Be(subjectId);
        loadedSession.SubjectStudentId.Should().Be(studentId);
        loadedSession.CreatedAtUtc.Should().Be(CreatedUtc);
        loadedSession.CreatedAtUtc.Kind.Should().Be(DateTimeKind.Utc);
        loadedSession.ExpiresAtUtc.Should().Be(CreatedUtc.AddMinutes(15));
        loadedSession.Status.Should().Be(ImpersonationSessionStatus.Active);

        loadedAudits.Should().ContainSingle();
        loadedAudits[0].ActorId.Should().Be(actorId);
        loadedAudits[0].SubjectId.Should().Be(subjectId);
        loadedAudits[0].ImpersonationSessionId.Should().Be(session.Id);
        loadedAudits[0].Action.Should().Be(ImpersonationAuditActions.SessionStart);
        loadedAudits[0].Outcome.Should().Be(ImpersonationAuditOutcome.Allowed);
        loadedAudits[0].OccurredAtUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Given_DuplicateOpaqueSessionId_When_AddingSecondSession_Then_SqliteEnforcesUniqueConstraint()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ImpersonationSqliteDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var setup = new ImpersonationSqliteDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var duplicateOpaqueId = new CryptoOpaqueSessionIdGenerator().Generate();
        var first = ImpersonationSession.Create(
            Guid.NewGuid(),
            duplicateOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Ticket SUP-701",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;
        var second = ImpersonationSession.Create(
            Guid.NewGuid(),
            duplicateOpaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Ticket SUP-702",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;

        await using (var firstWriter = new ImpersonationSqliteDbContext(options))
        {
            await new EfCoreImpersonationSessionStore(firstWriter).AddAsync(first);
        }

        // Act
        await using var secondWriter = new ImpersonationSqliteDbContext(options);
        var act = async () => await new EfCoreImpersonationSessionStore(secondWriter).AddAsync(second);

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Given_PersistedActiveSession_When_UpdatedToRevoked_Then_PersistsNewStatusVersionAndReason()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ImpersonationSqliteDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var setup = new ImpersonationSqliteDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var opaqueId = new CryptoOpaqueSessionIdGenerator().Generate();
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            opaqueId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "Ticket SUP-703",
            CreatedUtc,
            CreatedUtc.AddMinutes(15)).Value!;

        await using (var writer = new ImpersonationSqliteDbContext(options))
        {
            await new EfCoreImpersonationSessionStore(writer).AddAsync(session);
        }

        // Act
        await using (var updater = new ImpersonationSqliteDbContext(options))
        {
            var store = new EfCoreImpersonationSessionStore(updater);
            var existing = await store.FindByOpaqueIdAsync(opaqueId);
            existing!.Revoke(CreatedUtc.AddMinutes(2), "Emergency revocation");
            await store.UpdateAsync(existing);
        }

        // Assert
        await using var verifier = new ImpersonationSqliteDbContext(options);
        var reloaded = await new EfCoreImpersonationSessionStore(verifier).FindByOpaqueIdAsync(opaqueId);
        reloaded!.Status.Should().Be(ImpersonationSessionStatus.Revoked);
        reloaded.RevocationReason.Should().Be("Emergency revocation");
        reloaded.EndedAtUtc.Should().Be(CreatedUtc.AddMinutes(2));
        reloaded.Version.Should().Be(1);
    }
}
