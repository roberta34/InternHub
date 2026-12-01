using System.Data.Common;
using FluentAssertions;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Tests.Unit.Impersonation.Fakes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace InternHub.Tests.Integration.Impersonation;

[Collection("Integration")]
public sealed class EfCoreImpersonationConcurrencyAndConsistencyTests
{
    private static readonly DateTime NowUtc = new(2027, 6, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_SqlitePartialUniqueIndex_When_InsertingSecondActiveSessionForSameActor_Then_ThrowsAndAllowsAfterStop()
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
        var generator = new CryptoOpaqueSessionIdGenerator();
        var first = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorId,
            Guid.NewGuid(),
            null,
            "Support ticket SUP-801",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var duplicate = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorId,
            Guid.NewGuid(),
            null,
            "Support ticket SUP-802",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var afterStop = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorId,
            Guid.NewGuid(),
            null,
            "Support ticket SUP-803",
            NowUtc.AddMinutes(5),
            NowUtc.AddMinutes(20)).Value!;

        await using (var writer = new ImpersonationSqliteDbContext(options))
        {
            await new EfCoreImpersonationSessionStore(writer).AddAsync(first);
        }

        // Act
        await using var duplicateContext = new ImpersonationSqliteDbContext(options);
        var insertDuplicate = async () => await new EfCoreImpersonationSessionStore(duplicateContext).AddAsync(duplicate);

        // Assert
        await insertDuplicate.Should().ThrowAsync<DbUpdateException>();

        await using (var stopContext = new ImpersonationSqliteDbContext(options))
        {
            var store = new EfCoreImpersonationSessionStore(stopContext);
            var existing = await store.FindByOpaqueIdAsync(first.OpaqueSessionId);
            existing!.Stop(NowUtc.AddMinutes(3));
            await store.UpdateAsync(existing);
        }

        await using (var secondActiveContext = new ImpersonationSqliteDbContext(options))
        {
            await new EfCoreImpersonationSessionStore(secondActiveContext).AddAsync(afterStop);
        }

        await using var verifier = new ImpersonationSqliteDbContext(options);
        var sessions = await verifier.ImpersonationSessions.AsNoTracking().ToListAsync();
        sessions.Should().HaveCount(2);
        sessions.Count(session => session.Status == ImpersonationSessionStatus.Active).Should().Be(1);
    }

    [Fact]
    public async Task Given_TwoSimultaneousSqliteStartsForSameActor_When_TransactionsOverlap_Then_ExactlyOneSucceeds()
    {
        // Arrange
        using var dbFile = new TempSqliteDatabase();
        await dbFile.InitializeAsync();
        var actorId = Guid.NewGuid();
        var subjectA = Guid.NewGuid();
        var subjectB = Guid.NewGuid();
        var generator = new CryptoOpaqueSessionIdGenerator();
        var sessionA = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorId,
            subjectA,
            null,
            "Concurrent ticket A",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var auditA = ImpersonationAuditRecord.Create(
            actorId,
            subjectA,
            sessionA.Id,
            ImpersonationAuditActions.SessionStart,
            sessionA.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);
        var sessionB = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorId,
            subjectB,
            null,
            "Concurrent ticket B",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var auditB = ImpersonationAuditRecord.Create(
            actorId,
            subjectB,
            sessionB.Id,
            ImpersonationAuditActions.SessionStart,
            sessionB.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);

        var signalA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var signalB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        ImpersonationSessionStartResult[] results;
        await using (var lockConnection = new SqliteConnection(dbFile.ConnectionString))
        {
            await lockConnection.OpenAsync();
            await using var writeLock = lockConnection.BeginTransaction();
            await using (var lockCommand = lockConnection.CreateCommand())
            {
                lockCommand.Transaction = writeLock;
                lockCommand.CommandText = "UPDATE ImpersonationSessions SET Reason = Reason;";
                await lockCommand.ExecuteNonQueryAsync();
            }

            var taskA = Task.Run(async () =>
            {
                await using var db = dbFile.CreateContext(new TransactionStartingSignalInterceptor(signalA));
                var store = new EfCoreImpersonationSessionStore(db, new EfCoreImpersonationAuditStore(db));
                return await store.TryStartWithAuditAsync(sessionA, auditA, NowUtc);
            });

            var taskB = Task.Run(async () =>
            {
                await using var db = dbFile.CreateContext(new TransactionStartingSignalInterceptor(signalB));
                var store = new EfCoreImpersonationSessionStore(db, new EfCoreImpersonationAuditStore(db));
                return await store.TryStartWithAuditAsync(sessionB, auditB, NowUtc);
            });

            await Task.WhenAll(signalA.Task, signalB.Task).WaitAsync(TimeSpan.FromSeconds(5));
            await writeLock.CommitAsync();

            results = await Task.WhenAll(taskA, taskB);
        }

        // Assert
        results.Count(result => result.Status == ImpersonationSessionStartStatus.Started).Should().Be(1);
        results.Count(result => result.Status == ImpersonationSessionStartStatus.ActiveSessionAlreadyExists).Should().Be(1);

        await using var verifier = dbFile.CreateContext();
        var persistedSessions = await verifier.ImpersonationSessions.AsNoTracking().ToListAsync();
        var persistedAudits = await verifier.ImpersonationAuditRecords.AsNoTracking().ToListAsync();

        persistedSessions.Should().ContainSingle(session =>
            session.ActorId == actorId &&
            session.Status == ImpersonationSessionStatus.Active);
        persistedAudits.Should().ContainSingle(record =>
            record.ActorId == actorId &&
            record.Action == ImpersonationAuditActions.SessionStart &&
            record.Outcome == ImpersonationAuditOutcome.Allowed);
    }

    [Fact]
    public async Task Given_SqliteAuditInsertFailure_When_StartingSession_Then_RollsBackTransactionLeavingNoOrphanSession()
    {
        // Arrange
        using var dbFile = new TempSqliteDatabase();
        await dbFile.InitializeAsync();
        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            new CryptoOpaqueSessionIdGenerator().Generate(),
            actorId,
            subjectId,
            null,
            "Support ticket SUP-804",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var audit = ImpersonationAuditRecord.Create(
            actorId,
            subjectId,
            session.Id,
            ImpersonationAuditActions.SessionStart,
            session.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);

        // Act
        await using var failingContext = dbFile.CreateContext(new FailOnAuditSaveInterceptor());
        var store = new EfCoreImpersonationSessionStore(
            failingContext,
            new EfCoreImpersonationAuditStore(failingContext));
        var act = async () => await store.TryStartWithAuditAsync(session, audit, NowUtc);

        // Assert
        await act.Should().ThrowAsync<IOException>();

        await using var verifier = dbFile.CreateContext();
        (await verifier.ImpersonationSessions.AsNoTracking().CountAsync()).Should().Be(0);
        (await verifier.ImpersonationAuditRecords.AsNoTracking().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Given_ExternalFailingAuditStore_When_StartingSqliteSession_Then_RollsBackSessionLeavingNoOrphan()
    {
        // Arrange
        using var dbFile = new TempSqliteDatabase();
        await dbFile.InitializeAsync();
        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            new CryptoOpaqueSessionIdGenerator().Generate(),
            actorId,
            subjectId,
            null,
            "Support ticket SUP-805",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var audit = ImpersonationAuditRecord.Create(
            actorId,
            subjectId,
            session.Id,
            ImpersonationAuditActions.SessionStart,
            session.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);

        // Act
        await using var context = dbFile.CreateContext();
        var store = new EfCoreImpersonationSessionStore(
            context,
            new FailingImpersonationAuditStore(ImpersonationAuditActions.SessionStart));
        var act = async () => await store.TryStartWithAuditAsync(session, audit, NowUtc);

        // Assert
        await act.Should().ThrowAsync<IOException>();

        await using var verifier = dbFile.CreateContext();
        (await verifier.ImpersonationSessions.AsNoTracking().CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(ImpersonationSessionTransitionKind.Stop)]
    [InlineData(ImpersonationSessionTransitionKind.Revoke)]
    [InlineData(ImpersonationSessionTransitionKind.Expire)]
    public async Task Given_SqliteAuditInsertFailure_When_TransitioningSessionLifecycle_Then_RollsBackLeavingSessionActive(
        ImpersonationSessionTransitionKind transition)
    {
        // Arrange
        using var dbFile = new TempSqliteDatabase();
        await dbFile.InitializeAsync();
        var actorId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var opaqueId = new CryptoOpaqueSessionIdGenerator().Generate();
        var session = ImpersonationSession.Create(
            Guid.NewGuid(),
            opaqueId,
            actorId,
            subjectId,
            null,
            "Support ticket SUP-806",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var startAudit = ImpersonationAuditRecord.Create(
            actorId,
            subjectId,
            session.Id,
            ImpersonationAuditActions.SessionStart,
            session.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);

        await using (var setup = dbFile.CreateContext())
        {
            var setupStore = new EfCoreImpersonationSessionStore(setup, new EfCoreImpersonationAuditStore(setup));
            var started = await setupStore.TryStartWithAuditAsync(session, startAudit, NowUtc);
            started.Status.Should().Be(ImpersonationSessionStartStatus.Started);
        }

        var transitionTimeUtc = transition == ImpersonationSessionTransitionKind.Expire
            ? NowUtc.AddMinutes(15)
            : NowUtc.AddMinutes(5);

        // Act
        await using var failingContext = dbFile.CreateContext(new FailOnAuditSaveInterceptor());
        var failingStore = new EfCoreImpersonationSessionStore(
            failingContext,
            new EfCoreImpersonationAuditStore(failingContext));
        var act = async () => await failingStore.TryTransitionWithAuditAsync(
            opaqueId,
            transition,
            transitionTimeUtc,
            revocationReason: "Security alert");

        // Assert
        await act.Should().ThrowAsync<IOException>();

        await using var verifier = dbFile.CreateContext();
        var reloaded = await verifier.ImpersonationSessions.AsNoTracking().SingleAsync();
        var audits = await verifier.ImpersonationAuditRecords.AsNoTracking().ToListAsync();
        reloaded.Status.Should().Be(ImpersonationSessionStatus.Active);
        reloaded.EndedAtUtc.Should().BeNull();
        reloaded.RevocationReason.Should().BeNull();
        reloaded.Version.Should().Be(0);
        audits.Should().ContainSingle(record => record.Action == ImpersonationAuditActions.SessionStart);
    }

    [Fact]
    public async Task Given_TwoSimultaneousSqliteStartsForDifferentActors_When_TransactionsOverlap_Then_BothSucceed()
    {
        // Arrange
        using var dbFile = new TempSqliteDatabase();
        await dbFile.InitializeAsync();
        var actorA = Guid.NewGuid();
        var actorB = Guid.NewGuid();
        var subjectA = Guid.NewGuid();
        var subjectB = Guid.NewGuid();
        var generator = new CryptoOpaqueSessionIdGenerator();
        var sessionA = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorA,
            subjectA,
            null,
            "Concurrent different actor A",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var auditA = ImpersonationAuditRecord.Create(
            actorA,
            subjectA,
            sessionA.Id,
            ImpersonationAuditActions.SessionStart,
            sessionA.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);
        var sessionB = ImpersonationSession.Create(
            Guid.NewGuid(),
            generator.Generate(),
            actorB,
            subjectB,
            null,
            "Concurrent different actor B",
            NowUtc,
            NowUtc.AddMinutes(15)).Value!;
        var auditB = ImpersonationAuditRecord.Create(
            actorB,
            subjectB,
            sessionB.Id,
            ImpersonationAuditActions.SessionStart,
            sessionB.Reason,
            ImpersonationAuditOutcome.Allowed,
            NowUtc);

        var signalA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var signalB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        ImpersonationSessionStartResult[] results;
        await using (var lockConnection = new SqliteConnection(dbFile.ConnectionString))
        {
            await lockConnection.OpenAsync();
            await using var writeLock = lockConnection.BeginTransaction();
            await using (var lockCommand = lockConnection.CreateCommand())
            {
                lockCommand.Transaction = writeLock;
                lockCommand.CommandText = "UPDATE ImpersonationSessions SET Reason = Reason;";
                await lockCommand.ExecuteNonQueryAsync();
            }

            var taskA = Task.Run(async () =>
            {
                await using var db = dbFile.CreateContext(new TransactionStartingSignalInterceptor(signalA));
                var store = new EfCoreImpersonationSessionStore(db, new EfCoreImpersonationAuditStore(db));
                return await store.TryStartWithAuditAsync(sessionA, auditA, NowUtc);
            });

            var taskB = Task.Run(async () =>
            {
                await using var db = dbFile.CreateContext(new TransactionStartingSignalInterceptor(signalB));
                var store = new EfCoreImpersonationSessionStore(db, new EfCoreImpersonationAuditStore(db));
                return await store.TryStartWithAuditAsync(sessionB, auditB, NowUtc);
            });

            await Task.WhenAll(signalA.Task, signalB.Task).WaitAsync(TimeSpan.FromSeconds(5));
            await writeLock.CommitAsync();

            results = await Task.WhenAll(taskA, taskB);
        }

        // Assert
        results.Should().OnlyContain(result => result.Status == ImpersonationSessionStartStatus.Started);

        await using var verifier = dbFile.CreateContext();
        var persistedSessions = await verifier.ImpersonationSessions.AsNoTracking().ToListAsync();
        var persistedAudits = await verifier.ImpersonationAuditRecords.AsNoTracking().ToListAsync();
        persistedSessions.Should().HaveCount(2);
        persistedSessions.Should().OnlyContain(session => session.Status == ImpersonationSessionStatus.Active);
        persistedAudits.Should().HaveCount(2);
    }

    [Fact]
    public async Task Given_ImpersonationEfCoreConfigurations_When_CreatingSqliteSchema_Then_GeneratesExpectedTablesAndConstraints()
    {
        // Arrange
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ImpersonationSqliteDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new ImpersonationSqliteDbContext(options);

        // Act
        var ddlScript = db.Database.GenerateCreateScript();
        await db.Database.EnsureCreatedAsync();

        var objects = new List<(string Type, string Name, string? Sql)>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT type, name, sql
                FROM sqlite_master
                WHERE type IN ('table', 'index')
                ORDER BY type, name;
                """;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                objects.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }
        }

        // Assert
        ddlScript.Should().Contain("ImpersonationSessions");
        ddlScript.Should().Contain("ImpersonationAuditRecords");
        ddlScript.Should().Contain("IX_ImpersonationSessions_ActorId_Active");
        ddlScript.Should().Contain("[Status] = 'Active'");

        objects.Should().Contain(item => item.Type == "table" && item.Name == "ImpersonationSessions");
        objects.Should().Contain(item => item.Type == "table" && item.Name == "ImpersonationAuditRecords");
        objects.Should().Contain(item =>
            item.Type == "index" &&
            item.Name == "IX_ImpersonationSessions_OpaqueSessionId" &&
            item.Sql != null &&
            item.Sql.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase));
        objects.Should().Contain(item =>
            item.Type == "index" &&
            item.Name == "IX_ImpersonationSessions_ActorId_Active" &&
            item.Sql != null &&
            item.Sql.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) &&
            item.Sql.Contains("WHERE [Status] = 'Active'", StringComparison.Ordinal));
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationSessions_ActorId_Status");
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationSessions_ExpiresAtUtc");
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_ImpersonationSessionId");
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_ActorId_OccurredAtUtc");
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_SubjectId_OccurredAtUtc");
        objects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_OccurredAtUtc");
    }

    private sealed class TransactionStartingSignalInterceptor(
        TaskCompletionSource signal) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            signal.TrySetResult();
            return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
        }
    }

    private sealed class FailOnAuditSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var hasAddedAudit = eventData.Context?.ChangeTracker
                .Entries<ImpersonationAuditRecord>()
                .Any(entry => entry.State == EntityState.Added) == true;

            if (hasAddedAudit)
            {
                throw new IOException("Simulated SQLite audit save failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class TempSqliteDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"internhub-impersonation-{Guid.NewGuid():N}.db");
        private readonly SqliteConnection _keepAlive;

        public TempSqliteDatabase()
        {
            ConnectionString = $"Data Source={_path};Default Timeout=2;Pooling=False";
            _keepAlive = new SqliteConnection(ConnectionString);
            _keepAlive.Open();
        }

        public string ConnectionString { get; }

        public async Task InitializeAsync()
        {
            await using var context = CreateContext();
            await context.Database.EnsureCreatedAsync();
        }

        public ImpersonationSqliteDbContext CreateContext(params IInterceptor[] interceptors)
        {
            var builder = new DbContextOptionsBuilder<ImpersonationSqliteDbContext>()
                .UseSqlite(ConnectionString);

            if (interceptors.Length > 0)
            {
                builder.AddInterceptors(interceptors);
            }

            return new ImpersonationSqliteDbContext(builder.Options);
        }

        public void Dispose()
        {
            _keepAlive.Dispose();

            foreach (var candidate in new[] { _path, $"{_path}-wal", $"{_path}-shm" })
            {
                if (File.Exists(candidate))
                {
                    File.Delete(candidate);
                }
            }
        }
    }
}
