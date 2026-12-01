using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Notifications;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace InternHub.Tests.Integration.Persistence;

[Collection("Integration")]
public sealed class AiEvaluationHistorySchemaIntegrationTests
{
    private static readonly DateTime Deadline =
        new(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_FreshSqliteDatabase_When_ProductionHostStarts_Then_CreatesHistorySchemaAndResolvesRepository()
    {
        // Arrange
        using var database = new TemporarySqliteDatabase();
        using var factory = new ProductionSqliteHostFactory(database.ConnectionString);

        // Act
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var repository = scope.ServiceProvider
            .GetRequiredService<IAiEvaluationHistoryRepository>();
        var createdHistory = AiEvaluationHistory.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "baseline",
            "prompt-v1",
            new string('a', 64),
            1,
            new[] { "c#" },
            new[] { "sql" },
            Deadline,
            Deadline.AddDays(30),
            "consent-v1");
        createdHistory.Status.Should().Be(InternHub.Api.Features.Shared.ResultStatus.Success);

        var saved = await repository.AddAsync(createdHistory.Value!);
        var persistedCount = await db.AiEvaluationHistories
            .AsNoTracking()
            .CountAsync();
        var cleanupWorkerRegistered = scope.ServiceProvider
            .GetServices<IHostedService>()
            .OfType<AiEvaluationHistoryExpirationCleanupWorker>()
            .Any();

        // Assert
        saved.Should().BeTrue();
        persistedCount.Should().Be(1);
        repository.Should().BeOfType<EfCoreAiEvaluationHistoryRepository>();
        cleanupWorkerRegistered.Should().BeFalse();
    }

    [Fact]
    public async Task Given_ExistingSqliteData_When_ProductionHostStartsRepeatedly_Then_CreatesHistoryTableAndPreservesData()
    {
        // Arrange
        using var database = CreateExistingDatabaseWithoutHistory();
        using (var firstFactory = new ProductionSqliteHostFactory(database.ConnectionString))
        using (var firstClient = firstFactory.CreateClient())
        {
            firstClient.Should().NotBeNull();
        }

        // Act
        using (var secondFactory = new ProductionSqliteHostFactory(database.ConnectionString))
        using (var secondClient = secondFactory.CreateClient())
        using (var scope = secondFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
            var historyTableCanBeQueried = await db.AiEvaluationHistories
                .AsNoTracking()
                .CountAsync();

            // Assert
            historyTableCanBeQueried.Should().Be(0);
            (await db.Students.AsNoTracking().SingleAsync(student => student.Id == database.StudentId))
                .Email.Should().Be("ada@example.com");
            (await db.Offers.AsNoTracking().SingleAsync(offer => offer.Id == database.OfferId))
                .Title.Should().Be("Backend Intern");
            (await db.InternshipCandidacies.AsNoTracking()
                    .SingleAsync(candidacy => candidacy.Id == database.CandidacyId))
                .Status.Should().Be(InternshipCandidacyStatus.Submitted);
            (await db.Users.AsNoTracking().SingleAsync(user => user.Id == database.UserId))
                .Email.Should().Be("ada@example.com");
            (await db.Roles.AsNoTracking().SingleAsync(role => role.Id == database.RoleId))
                .Name.Should().Be("Student");
            (await db.UserRoles.AsNoTracking().SingleAsync(userRole =>
                userRole.UserId == database.UserId &&
                userRole.RoleId == database.RoleId))
                .Should().NotBeNull();
            (await db.NotificationOutboxEntries.AsNoTracking()
                    .SingleAsync(entry => entry.Id == database.OutboxEntryId))
                .CandidacyId.Should().Be(database.CandidacyId);
        }
    }

    private static TemporarySqliteDatabase CreateExistingDatabaseWithoutHistory()
    {
        var database = new TemporarySqliteDatabase();
        using (var context = database.CreateContext())
        {
            context.Database.EnsureCreated();
            context.Students.Add(new Student(
                database.StudentId,
                "Ada Lovelace",
                "ada@example.com"));

            var offer = new Offer(
                "Backend Intern",
                "Example Company",
                "C#, SQLite",
                Deadline,
                2);
            database.OfferId = offer.Id;
            context.Offers.Add(offer);
            context.InternshipCandidacies.Add(new InternshipCandidacy(
                database.CandidacyId,
                database.StudentId,
                database.OfferId,
                Deadline.AddDays(-1),
                InternshipCandidacyStatus.Submitted));
            context.Users.Add(new ApplicationUser
            {
                Id = database.UserId,
                UserName = "ada",
                NormalizedUserName = "ADA",
                Email = "ada@example.com",
                NormalizedEmail = "ADA@EXAMPLE.COM"
            });
            context.Roles.Add(new IdentityRole<Guid>
            {
                Id = database.RoleId,
                Name = "Student",
                NormalizedName = "STUDENT"
            });
            context.UserRoles.Add(new IdentityUserRole<Guid>
            {
                UserId = database.UserId,
                RoleId = database.RoleId
            });
            context.NotificationOutboxEntries.Add(NotificationOutboxEntry
                .ShortlistedCandidacyWithdrawn(
                    database.OutboxEntryId,
                    database.CandidacyId,
                    database.OfferId,
                    database.StudentId,
                    Deadline.AddDays(-1)));
            context.SaveChanges();
            context.Database.ExecuteSqlRaw("DROP TABLE AiEvaluationHistories;");
        }

        return database;
    }

    private sealed class ProductionSqliteHostFactory(string connectionString)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<InternHubDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<InternHubDbContext>>();
                services.AddDbContext<InternHubDbContext>(options =>
                    options.UseSqlite(connectionString));
            });
        }
    }

    private sealed class TemporarySqliteDatabase : IDisposable
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(),
            $"internhub-ai-history-schema-{Guid.NewGuid():N}.db");

        public string ConnectionString => $"Data Source={_databasePath};Pooling=False";
        public Guid StudentId { get; } = Guid.NewGuid();
        public Guid OfferId { get; set; }
        public Guid CandidacyId { get; } = Guid.NewGuid();
        public Guid UserId { get; } = Guid.NewGuid();
        public Guid RoleId { get; } = Guid.NewGuid();
        public Guid OutboxEntryId { get; } = Guid.NewGuid();

        public InternHubDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<InternHubDbContext>()
                .UseSqlite(ConnectionString)
                .Options;

            return new InternHubDbContext(options);
        }

        public void Dispose()
        {
            File.Delete(_databasePath);
            File.Delete($"{_databasePath}-wal");
            File.Delete($"{_databasePath}-shm");
        }
    }
}
