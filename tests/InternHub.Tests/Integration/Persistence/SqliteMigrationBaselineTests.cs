using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Notifications;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InternHub.Tests.Integration.Persistence;

[Collection("Integration")]
public sealed class SqliteMigrationBaselineTests
{
    private static readonly DateTime Timestamp =
        new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_PopulatedDatabaseCopy_When_BaselinedRepeatedly_Then_PreservesDataAndRecordsInitialOnce()
    {
        using var files = new SqliteDatabaseFiles();
        await CreatePopulatedDatabaseAsync(files.SourceConnectionString);
        File.Copy(files.SourcePath, files.WorkingPath);

        using (var db = files.CreateWorkingContext())
        {
            db.MigrateAndBaseline();
            db.MigrateAndBaseline();

            var appliedMigrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            appliedMigrations.Should().Equal(db.Database.GetMigrations());
            appliedMigrations[0].Should().EndWith("_Initial");

            (await db.Offers.CountAsync()).Should().Be(1);
            (await db.Students.CountAsync()).Should().Be(1);
            (await db.InternshipCandidacies.CountAsync()).Should().Be(1);
            (await db.Users.CountAsync()).Should().Be(1);
            (await db.Roles.CountAsync()).Should().Be(1);
            (await db.UserRoles.CountAsync()).Should().Be(1);
            (await db.UserClaims.CountAsync()).Should().Be(1);
            (await db.UserLogins.CountAsync()).Should().Be(1);
            (await db.UserTokens.CountAsync()).Should().Be(1);
            (await db.RoleClaims.CountAsync()).Should().Be(1);
            (await db.NotificationOutboxEntries.CountAsync()).Should().Be(1);
            (await db.AiEvaluationHistories.CountAsync()).Should().Be(1);

            (await db.AiEvaluationHistories.SingleAsync())
                .Provider.Should().Be("offline-baseline");
            (await db.Offers.SingleAsync()).Title.Should().Be("Migration Test Offer");
            (await db.Students.SingleAsync()).Email.Should().Be("student@example.test");

            await AssertIndexExistsAsync(
                db,
                "IX_InternshipCandidacies_StudentId_OfferId");
            await AssertIndexExistsAsync(
                db,
                "IX_AiEvaluationHistories_StudentId_EvaluatedAtUtc");
            await AssertIndexExistsAsync(
                db,
                "IX_AiEvaluationHistories_ExpiresAtUtc");
        }
    }

    [Fact]
    public async Task Given_PopulatedDatabaseCopy_When_RollingBackMigration_Then_RestoresBackupExactly()
    {
        using var files = new SqliteDatabaseFiles();
        await CreatePopulatedDatabaseAsync(files.SourceConnectionString);
        File.Copy(files.SourcePath, files.BackupPath);
        File.Copy(files.SourcePath, files.WorkingPath);
        var originalHash = await ComputeHashAsync(files.BackupPath);

        using (var db = files.CreateWorkingContext())
        {
            db.MigrateAndBaseline();
            (await db.Database.GetAppliedMigrationsAsync()).Should().Equal(db.Database.GetMigrations());
        }

        File.Copy(files.BackupPath, files.WorkingPath, overwrite: true);

        (await ComputeHashAsync(files.WorkingPath)).Should().Be(originalHash);
        using var restoredDb = files.CreateWorkingContext();
        (await restoredDb.Offers.CountAsync()).Should().Be(1);
        (await restoredDb.Students.CountAsync()).Should().Be(1);
        (await restoredDb.InternshipCandidacies.CountAsync()).Should().Be(1);
        (await restoredDb.Users.CountAsync()).Should().Be(1);
        (await restoredDb.Roles.CountAsync()).Should().Be(1);
        (await restoredDb.UserRoles.CountAsync()).Should().Be(1);
        (await restoredDb.UserClaims.CountAsync()).Should().Be(1);
        (await restoredDb.UserLogins.CountAsync()).Should().Be(1);
        (await restoredDb.UserTokens.CountAsync()).Should().Be(1);
        (await restoredDb.RoleClaims.CountAsync()).Should().Be(1);
        (await restoredDb.NotificationOutboxEntries.CountAsync()).Should().Be(1);
        (await restoredDb.AiEvaluationHistories.CountAsync()).Should().Be(1);
        (await restoredDb.Database.GetAppliedMigrationsAsync()).Should().BeEmpty();
    }

    public static IEnumerable<object[]> BaselineMigrations()
    {
        using var db = CreateInMemoryContext();
        return db.Database.GetMigrations().Select(migration => new object[] { migration }).ToArray();
    }

    [Theory]
    [MemberData(nameof(BaselineMigrations))]
    public async Task Given_MigratedDatabaseWithoutHistory_When_Baselined_Then_ReachesLatestSchemaAndPreservesData(
        string migrationId)
    {
        // Arrange
        using var files = new SqliteDatabaseFiles();
        var studentId = Guid.NewGuid();
        var offerId = Guid.NewGuid();
        var candidacyId = Guid.NewGuid();
        await using (var source = new InternHubDbContext(new DbContextOptionsBuilder<InternHubDbContext>()
                         .UseSqlite(files.SourceConnectionString)
                         .Options))
        {
            await source.GetService<IMigrator>().MigrateAsync(migrationId);

            // Current entity mappings can require columns that do not exist at this migration.
            await source.Database.ExecuteSqlAsync($"""
                INSERT INTO Students (Id, FullName, Email)
                VALUES ({studentId}, 'Baseline Sentinel', 'sentinel@example.test');
                INSERT INTO Offers (Id, Title, CompanyName, Requirements, Deadline, MaximumAvailableSlots, IsClosed, Version)
                VALUES ({offerId}, 'Baseline Sentinel Offer', 'Example Company', 'C#', {Timestamp.AddDays(10)}, 2, 0, 0);
                INSERT INTO InternshipCandidacies (Id, StudentId, OfferId, ApplicationDate, Status)
                VALUES ({candidacyId}, {studentId}, {offerId}, {Timestamp}, 'Submitted');
                """);
            await source.Database.ExecuteSqlRawAsync("""DROP TABLE "__EFMigrationsHistory";""");
        }

        File.Copy(files.SourcePath, files.WorkingPath);
        await using var db = files.CreateWorkingContext();

        // Act
        db.MigrateAndBaseline();

        // Assert
        (await db.Database.GetAppliedMigrationsAsync()).Should().Equal(db.Database.GetMigrations());

        await using var fresh = CreateInMemoryContext();
        await fresh.Database.OpenConnectionAsync();
        await fresh.Database.MigrateAsync();
        const string schemaQuery = """
            SELECT sql AS Value FROM sqlite_master
            WHERE type IN ('table', 'index') AND name NOT GLOB 'sqlite_*'
              AND name NOT IN ('__EFMigrationsHistory', '__EFMigrationsLock')
            ORDER BY type, name;
            """;
        var schema = await db.Database.SqlQueryRaw<string>(schemaQuery).ToArrayAsync();
        schema.Should().Equal(await fresh.Database.SqlQueryRaw<string>(schemaQuery).ToArrayAsync());

        var student = await db.Students.AsNoTracking().SingleAsync();
        student.Id.Should().Be(studentId);
        student.FullName.Should().Be("Baseline Sentinel");
        student.Email.Should().Be("sentinel@example.test");

        var offer = await db.Offers.AsNoTracking().SingleAsync();
        offer.Id.Should().Be(offerId);
        offer.Title.Should().Be("Baseline Sentinel Offer");
        offer.Deadline.Should().Be(Timestamp.AddDays(10));

        var candidacy = await db.InternshipCandidacies.AsNoTracking().SingleAsync();
        candidacy.Id.Should().Be(candidacyId);
        candidacy.StudentId.Should().Be(studentId);
        candidacy.OfferId.Should().Be(offerId);
        candidacy.ApplicationDate.Should().Be(Timestamp);
        candidacy.Status.Should().Be(InternshipCandidacyStatus.Submitted);
    }

    private static InternHubDbContext CreateInMemoryContext() =>
        new(new DbContextOptionsBuilder<InternHubDbContext>().UseSqlite("Data Source=:memory:").Options);


    private static async Task CreatePopulatedDatabaseAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<InternHubDbContext>()
            .UseSqlite(connectionString)
            .Options;

        await using var db = new InternHubDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var studentId = Guid.NewGuid();
        var student = new Student(studentId, "Migration Test Student", "student@example.test");
        var offer = new Offer(
            "Migration Test Offer",
            "Example Company",
            "C#, SQLite",
            Timestamp.AddDays(10),
            1);
        var candidacy = new InternshipCandidacy(
            Guid.NewGuid(),
            studentId,
            offer.Id,
            Timestamp,
            InternshipCandidacyStatus.Submitted);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = "migration-test",
            NormalizedUserName = "MIGRATION-TEST",
            Email = "student@example.test",
            NormalizedEmail = "STUDENT@EXAMPLE.TEST",
            StudentId = studentId
        };
        var role = new IdentityRole<Guid>
        {
            Id = Guid.NewGuid(),
            Name = "Student",
            NormalizedName = "STUDENT"
        };
        var history = AiEvaluationHistory.Create(
            studentId,
            offer.Id,
            "offline-baseline",
            "prompt-test",
            new string('b', 64),
            1,
            ["c#"],
            ["sql"],
            Timestamp,
            Timestamp.AddDays(30),
            "consent-test");

        history.Status.Should().Be(InternHub.Api.Features.Shared.ResultStatus.Success);
        db.Students.Add(student);
        db.Offers.Add(offer);
        db.InternshipCandidacies.Add(candidacy);
        db.Users.Add(user);
        db.Roles.Add(role);
        db.UserRoles.Add(new IdentityUserRole<Guid>
        {
            UserId = user.Id,
            RoleId = role.Id
        });
        db.UserClaims.Add(new IdentityUserClaim<Guid>
        {
            UserId = user.Id,
            ClaimType = "permission",
            ClaimValue = "view"
        });
        db.UserLogins.Add(new IdentityUserLogin<Guid>
        {
            UserId = user.Id,
            LoginProvider = "synthetic",
            ProviderKey = "migration-test",
            ProviderDisplayName = "Synthetic"
        });
        db.UserTokens.Add(new IdentityUserToken<Guid>
        {
            UserId = user.Id,
            LoginProvider = "synthetic",
            Name = "migration-test",
            Value = "synthetic-token"
        });
        db.RoleClaims.Add(new IdentityRoleClaim<Guid>
        {
            RoleId = role.Id,
            ClaimType = "permission",
            ClaimValue = "view"
        });
        db.NotificationOutboxEntries.Add(
            NotificationOutboxEntry.ShortlistedCandidacyWithdrawn(
                Guid.NewGuid(),
                candidacy.Id,
                offer.Id,
                studentId,
                Timestamp));
        db.AiEvaluationHistories.Add(history.Value!);

        await db.SaveChangesAsync();
    }

    private static async Task AssertIndexExistsAsync(
        InternHubDbContext db,
        string indexName)
    {
        await db.Database.OpenConnectionAsync();
        var connection = db.Database.GetDbConnection();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = @name;";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@name";
            parameter.Value = indexName;
            command.Parameters.Add(parameter);

            Convert.ToInt32(await command.ExecuteScalarAsync()).Should().Be(1);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<string> ComputeHashAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        var hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream);
        return Convert.ToHexString(hash);
    }

    private sealed class SqliteDatabaseFiles : IDisposable
    {
        private readonly string _directory = Path.Combine(
            Path.GetTempPath(),
            $"internhub-migration-{Guid.NewGuid():N}");

        public SqliteDatabaseFiles()
        {
            Directory.CreateDirectory(_directory);
        }

        public string SourcePath => Path.Combine(_directory, "source.db");
        public string BackupPath => Path.Combine(_directory, "backup.db");
        public string WorkingPath => Path.Combine(_directory, "working.db");

        public string SourceConnectionString =>
            $"Data Source={SourcePath};Pooling=False";

        public InternHubDbContext CreateWorkingContext()
        {
            var options = new DbContextOptionsBuilder<InternHubDbContext>()
                .UseSqlite($"Data Source={WorkingPath};Pooling=False")
                .Options;

            return new InternHubDbContext(options);
        }

        public void Dispose()
        {
            foreach (var path in new[] { SourcePath, BackupPath, WorkingPath })
            {
                File.Delete(path);
                File.Delete($"{path}-wal");
                File.Delete($"{path}-shm");
            }

            Directory.Delete(_directory);
        }
    }
}
