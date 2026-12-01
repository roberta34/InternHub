using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Integration.AIHistory;

public sealed class EfCoreAiEvaluationHistoryRepositoryTests
{
    private static readonly DateTime NowUtc =
        new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime EvaluatedAtUtc =
        new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_HistoryAdded_When_ReopeningSqliteFile_Then_PersistsAllMappedProperties()
    {
        // Arrange
        using var database = new SqliteFileDatabase();
        await database.EnsureCreatedAsync();
        var history = CreateHistory(studentId: Guid.NewGuid());

        using (var context = database.CreateContext())
        {
            var repository = new EfCoreAiEvaluationHistoryRepository(
                context,
                new FixedTimeProvider(NowUtc));

            // Act
            var added = await repository.AddAsync(history);

            // Assert
            added.Should().BeTrue();
        }

        using var reopenedContext = database.CreateContext();
        var reopenedRepository = new EfCoreAiEvaluationHistoryRepository(
            reopenedContext,
            new FixedTimeProvider(NowUtc));
        var persisted = await reopenedRepository.GetByStudentAsync(history.StudentId);

        persisted.Should().ContainSingle();
        persisted[0].Id.Should().Be(history.Id);
        persisted[0].StudentId.Should().Be(history.StudentId);
        persisted[0].OfferId.Should().Be(history.OfferId);
        persisted[0].Provider.Should().Be(history.Provider);
        persisted[0].PromptVersion.Should().Be(history.PromptVersion);
        persisted[0].CvFingerprint.Should().Be(history.CvFingerprint);
        persisted[0].KeyVersion.Should().Be(history.KeyVersion);
        persisted[0].MatchedSkillsNormalized.Should().Equal("C#", "SQL");
        persisted[0].MissingSkillsNormalized.Should().Equal("Docker");
        persisted[0].EvaluatedAtUtc.Should().Be(history.EvaluatedAtUtc);
        persisted[0].ExpiresAtUtc.Should().Be(history.ExpiresAtUtc);
        persisted[0].ConsentVersion.Should().Be(history.ConsentVersion);
    }

    [Fact]
    public async Task Given_SqliteRejectsInsert_When_AddingHistory_Then_ReturnsFalseAndDetachesEntity()
    {
        // Arrange
        using var database = new SqliteFileDatabase();
        await database.EnsureCreatedAsync();
        await using (var setupContext = database.CreateContext())
        {
            await setupContext.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER RejectAiEvaluationHistoryInsert
                BEFORE INSERT ON AiEvaluationHistories
                BEGIN
                    SELECT RAISE(ABORT, 'synthetic database failure');
                END;
                """);
        }

        await using var context = database.CreateContext();
        var repository = new EfCoreAiEvaluationHistoryRepository(
            context,
            new FixedTimeProvider(NowUtc));
        var history = CreateHistory(Guid.NewGuid());

        // Act
        var added = await repository.AddAsync(history);

        // Assert
        added.Should().BeFalse();
        context.Entry(history).State.Should().Be(EntityState.Detached);
    }

    [Fact]
    public async Task Given_HistoryForMultipleStudentsAndExpiredRows_When_GettingByStudent_Then_ReturnsOnlyUnexpiredOwnedRows()
    {
        // Arrange
        using var database = new SqliteFileDatabase();
        await database.EnsureCreatedAsync();
        var requestedStudentId = Guid.NewGuid();
        var otherStudentId = Guid.NewGuid();
        var latestOwnedHistory = CreateHistory(
            studentId: requestedStudentId,
            evaluatedAtUtc: EvaluatedAtUtc.AddDays(1));
        var olderOwnedHistory = CreateHistory(
            studentId: requestedStudentId,
            evaluatedAtUtc: EvaluatedAtUtc);
        var expiredOwnedHistory = CreateHistory(
            studentId: requestedStudentId,
            evaluatedAtUtc: EvaluatedAtUtc.AddDays(2),
            expiresAtUtc: NowUtc);
        var otherStudentHistory = CreateHistory(
            studentId: otherStudentId,
            evaluatedAtUtc: EvaluatedAtUtc.AddDays(3));

        using (var context = database.CreateContext())
        {
            var repository = new EfCoreAiEvaluationHistoryRepository(
                context,
                new FixedTimeProvider(NowUtc));
            await repository.AddAsync(latestOwnedHistory);
            await repository.AddAsync(olderOwnedHistory);
            await repository.AddAsync(expiredOwnedHistory);
            await repository.AddAsync(otherStudentHistory);
        }

        using var readContext = database.CreateContext();
        var readRepository = new EfCoreAiEvaluationHistoryRepository(
            readContext,
            new FixedTimeProvider(NowUtc));

        // Act
        var histories = await readRepository.GetByStudentAsync(requestedStudentId);

        // Assert
        histories.Select(history => history.Id)
            .Should()
            .Equal(latestOwnedHistory.Id, olderOwnedHistory.Id);
        histories.Should().OnlyContain(history =>
            history.StudentId == requestedStudentId &&
            history.ExpiresAtUtc > NowUtc);
    }

    [Fact]
    public async Task Given_HistoryRows_When_DeletingByStudent_Then_RemovesOnlyThatStudentsRows()
    {
        // Arrange
        using var database = new SqliteFileDatabase();
        await database.EnsureCreatedAsync();
        var studentId = Guid.NewGuid();
        var ownedHistory = CreateHistory(studentId: studentId);
        var otherStudentHistory = CreateHistory(studentId: Guid.NewGuid());

        using (var context = database.CreateContext())
        {
            var repository = new EfCoreAiEvaluationHistoryRepository(
                context,
                new FixedTimeProvider(NowUtc));
            await repository.AddAsync(ownedHistory);
            await repository.AddAsync(otherStudentHistory);
        }

        using var deleteContext = database.CreateContext();
        var deleteRepository = new EfCoreAiEvaluationHistoryRepository(
            deleteContext,
            new FixedTimeProvider(NowUtc));

        // Act
        var deletedCount = await deleteRepository.DeleteByStudentAsync(studentId);

        // Assert
        deletedCount.Should().Be(1);
        using var verificationContext = database.CreateContext();
        var remaining = await verificationContext.AiEvaluationHistories
            .AsNoTracking()
            .ToListAsync();
        remaining.Should().ContainSingle()
            .Which.StudentId.Should().Be(otherStudentHistory.StudentId);
    }

    [Fact]
    public async Task Given_ExpiredAndCurrentHistoryRows_When_DeletingExpired_Then_RemovesOnlyExpiredRows()
    {
        // Arrange
        using var database = new SqliteFileDatabase();
        await database.EnsureCreatedAsync();
        var expiredHistory = CreateHistory(
            studentId: Guid.NewGuid(),
            expiresAtUtc: NowUtc);
        var currentHistory = CreateHistory(
            studentId: Guid.NewGuid(),
            expiresAtUtc: NowUtc.AddTicks(1));

        using (var context = database.CreateContext())
        {
            var repository = new EfCoreAiEvaluationHistoryRepository(
                context,
                new FixedTimeProvider(NowUtc));
            await repository.AddAsync(expiredHistory);
            await repository.AddAsync(currentHistory);
        }

        using var deleteContext = database.CreateContext();
        var deleteRepository = new EfCoreAiEvaluationHistoryRepository(
            deleteContext,
            new FixedTimeProvider(NowUtc));

        // Act
        var deletedCount = await deleteRepository.DeleteExpiredAsync();

        // Assert
        deletedCount.Should().Be(1);
        using var verificationContext = database.CreateContext();
        var remaining = await verificationContext.AiEvaluationHistories
            .AsNoTracking()
            .ToListAsync();
        remaining.Should().ContainSingle()
            .Which.Id.Should().Be(currentHistory.Id);
    }

    private static AiEvaluationHistory CreateHistory(
        Guid studentId,
        DateTime? evaluatedAtUtc = null,
        DateTime? expiresAtUtc = null)
    {
        var result = AiEvaluationHistory.Create(
            studentId,
            Guid.NewGuid(),
            "Baseline",
            "prompt-v1",
            "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            1,
            ["C#", "SQL"],
            ["Docker"],
            evaluatedAtUtc ?? EvaluatedAtUtc,
            expiresAtUtc ?? NowUtc.AddDays(30),
            "consent-v1");

        return result.Value!;
    }

    private sealed class FixedTimeProvider(DateTime nowUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(nowUtc);
    }

    private sealed class SqliteFileDatabase : IDisposable
    {
        private readonly DbContextOptions<AiHistorySqliteDbContext> _options;

        public SqliteFileDatabase()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"internhub-ai-history-{Guid.NewGuid():N}.db");
            _options = new DbContextOptionsBuilder<AiHistorySqliteDbContext>()
                .UseSqlite($"Data Source={Path};Pooling=False")
                .Options;
        }

        private string Path { get; }

        public AiHistorySqliteDbContext CreateContext() => new(_options);

        public async Task EnsureCreatedAsync()
        {
            await using var context = CreateContext();
            await context.Database.EnsureCreatedAsync();
        }

        public void Dispose()
        {
            DeleteIfExists(Path);
            DeleteIfExists($"{Path}-wal");
            DeleteIfExists($"{Path}-shm");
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
