using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace InternHub.Tests.Integration.Impersonation;

[Collection("Integration")]
public sealed class ImpersonationProductionPersistenceTests
{
    private const string InitialMigrationId = "20261201141340_Initial";
    private const string AdminEmail = "seeded-admin@example.test";
    private const string AdminPassword = "Admin#SeedPassword2027!";
    private static readonly DateTime FixedUtc = new(2027, 7, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_FreshSqliteDatabase_When_ProductionHostStarts_Then_AppliesAddSupportImpersonationMigrationWithAllConstraintsAndResolvesEfCoreStores()
    {
        // Arrange
        using var database = new TempProductionSqliteDatabase();
        using var factory = new ProductionHostFactory(database.ConnectionString);

        // Act
        using var client = factory.CreateClient();
        using var scopeA = factory.Services.CreateScope();
        using var scopeB = factory.Services.CreateScope();
        var db = scopeA.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var sessionStoreA = scopeA.ServiceProvider.GetRequiredService<IImpersonationSessionStore>();
        var auditStoreA = scopeA.ServiceProvider.GetRequiredService<IImpersonationAuditStore>();
        var sessionStoreB = scopeB.ServiceProvider.GetRequiredService<IImpersonationSessionStore>();

        var appliedMigrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var hasPendingModelChanges = db.Database.HasPendingModelChanges();
        var schemaObjects = await QuerySchemaObjectsAsync(db);

        // Assert
        sessionStoreA.Should().BeOfType<EfCoreImpersonationSessionStore>();
        auditStoreA.Should().BeOfType<EfCoreImpersonationAuditStore>();
        sessionStoreB.Should().BeOfType<EfCoreImpersonationSessionStore>();
        sessionStoreB.Should().NotBeSameAs(sessionStoreA);

        hasPendingModelChanges.Should().BeFalse();
        appliedMigrations.Should().HaveCount(2);
        appliedMigrations[0].Should().Be(InitialMigrationId);
        appliedMigrations[1].Should().EndWith("_AddSupportImpersonation");

        schemaObjects.Should().Contain(item => item.Type == "table" && item.Name == "ImpersonationSessions");
        schemaObjects.Should().Contain(item => item.Type == "table" && item.Name == "ImpersonationAuditRecords");
        schemaObjects.Should().Contain(item => item.Type == "table" && item.Name == "AiEvaluationHistories");
        schemaObjects.Should().Contain(item =>
            item.Type == "index" &&
            item.Name == "IX_ImpersonationSessions_OpaqueSessionId" &&
            item.Sql != null &&
            item.Sql.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase));
        schemaObjects.Should().Contain(item =>
            item.Type == "index" &&
            item.Name == "IX_ImpersonationSessions_ActorId_Active" &&
            item.Sql != null &&
            item.Sql.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) &&
            item.Sql.Contains("WHERE [Status] = 'Active'", StringComparison.Ordinal));
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationSessions_ActorId_Status");
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationSessions_ExpiresAtUtc");
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_ImpersonationSessionId");
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_ActorId_OccurredAtUtc");
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_SubjectId_OccurredAtUtc");
        schemaObjects.Should().Contain(item => item.Type == "index" && item.Name == "IX_ImpersonationAuditRecords_OccurredAtUtc");
    }

    [Fact]
    public async Task Given_DatabaseAtInitialMigration_When_MigratingUpAndDown_Then_AddsAndRemovesOnlyImpersonationTablesPreservingAiHistory()
    {
        // Arrange
        using var database = new TempProductionSqliteDatabase();
        var historyId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var offerId = Guid.NewGuid();

        await using (var initialContext = database.CreateContext())
        {
            var migrator = initialContext.GetService<IMigrator>();
            await migrator.MigrateAsync(InitialMigrationId);

            var history = AiEvaluationHistory.Create(
                studentId,
                offerId,
                "baseline",
                "keyword-baseline-v1",
                new string('c', 64),
                1,
                ["c#"],
                ["docker"],
                FixedUtc,
                FixedUtc.AddDays(30),
                "consent-v1");
            history.Status.Should().Be(InternHub.Api.Features.Shared.ResultStatus.Success);
            historyId = history.Value!.Id;
            initialContext.AiEvaluationHistories.Add(history.Value);
            await initialContext.SaveChangesAsync();
        }

        // Act — upgrade to latest (applies AddSupportImpersonation)
        await using (var upgradeContext = database.CreateContext())
        {
            upgradeContext.MigrateAndBaseline();
            var appliedAfterUp = (await upgradeContext.Database.GetAppliedMigrationsAsync()).ToArray();
            appliedAfterUp.Should().HaveCount(2);
            appliedAfterUp[1].Should().EndWith("_AddSupportImpersonation");
            (await upgradeContext.AiEvaluationHistories.AsNoTracking().SingleAsync(h => h.Id == historyId))
                .Provider.Should().Be("baseline");

            // Roll back only AddSupportImpersonation to Initial
            var migrator = upgradeContext.GetService<IMigrator>();
            await migrator.MigrateAsync(InitialMigrationId);
        }

        // Assert — Impersonation tables removed, Initial & AI History intact
        await using var verifyContext = database.CreateContext();
        var tablesAfterDown = (await QuerySchemaObjectsAsync(verifyContext))
            .Where(item => item.Type == "table")
            .Select(item => item.Name)
            .ToArray();

        tablesAfterDown.Should().NotContain("ImpersonationSessions");
        tablesAfterDown.Should().NotContain("ImpersonationAuditRecords");
        tablesAfterDown.Should().Contain("AiEvaluationHistories");
        tablesAfterDown.Should().Contain("Students");
        tablesAfterDown.Should().Contain("Offers");
        (await verifyContext.AiEvaluationHistories.AsNoTracking().SingleAsync(h => h.Id == historyId))
            .StudentId.Should().Be(studentId);
    }

    [Fact]
    public async Task Given_ProductionDiWithSeededAdmin_When_RunningSessionAcrossScopesAndRestart_Then_PersistsInInternHubDbContextAndKeepsAiHistoryWorking()
    {
        // Arrange
        using var database = new TempProductionSqliteDatabase();
        Guid studentUserId;
        Guid studentId;
        StartImpersonationResponse started;

        using (var firstHost = new ProductionHostFactory(database.ConnectionString, AdminEmail, AdminPassword))
        {
            using var client = firstHost.CreateClient();
            (studentUserId, studentId) = await SeedStudentAccountAsync(firstHost, "Prod Persist Student", "prod-student@example.test");

            var token = await LoginAsync(client, AdminEmail, AdminPassword);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var startResponse = await client.PostAsJsonAsync(
                "/api/v1/support/impersonation/sessions",
                new StartImpersonationRequest(studentUserId, "Production persistence ticket SUP-3001"));
            startResponse.StatusCode.Should().Be(HttpStatusCode.Created);
            started = (await startResponse.Content.ReadFromJsonAsync<StartImpersonationResponse>())!;

            // Verify a separate DI scope sees the same persisted session and audit record
            using var secondScope = firstHost.Services.CreateScope();
            var secondScopeStore = secondScope.ServiceProvider.GetRequiredService<IImpersonationSessionStore>();
            var secondScopeAudits = secondScope.ServiceProvider.GetRequiredService<IImpersonationAuditStore>();
            var foundAcrossScope = await secondScopeStore.FindByOpaqueIdAsync(started.OpaqueSessionId);
            foundAcrossScope.Should().NotBeNull();
            foundAcrossScope!.Id.Should().Be(started.SessionId);
            (await secondScopeAudits.GetBySessionIdAsync(started.SessionId)).Should().ContainSingle();

            // Verify AI History repository continues working on the same InternHubDbContext
            var historyRepo = secondScope.ServiceProvider.GetRequiredService<IAiEvaluationHistoryRepository>();
            var historyEntry = AiEvaluationHistory.Create(
                studentId,
                Guid.NewGuid(),
                "baseline",
                "keyword-baseline-v1",
                new string('d', 64),
                1,
                ["c#"],
                ["sql"],
                DateTime.UtcNow,
                DateTime.UtcNow.AddDays(30),
                "consent-v1");
            (await historyRepo.AddAsync(historyEntry.Value!)).Should().BeTrue();
        }

        // Act — restart production host against the same SQLite database file
        using var restartedHost = new ProductionHostFactory(database.ConnectionString, AdminEmail, AdminPassword);
        using var restartedClient = restartedHost.CreateClient();
        var restartedToken = await LoginAsync(restartedClient, AdminEmail, AdminPassword);
        restartedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", restartedToken);

        using var currentResponse = await restartedClient.GetAsync("/api/v1/support/impersonation/sessions/current");
        var current = await currentResponse.Content.ReadFromJsonAsync<ImpersonationSessionStatusResponse>();

        // Assert
        currentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        current!.SessionId.Should().Be(started.SessionId);
        current.SubjectId.Should().Be(studentUserId);

        using var verifyScope = restartedHost.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        (await verifyDb.ImpersonationSessions.AsNoTracking().CountAsync()).Should().Be(1);
        (await verifyDb.ImpersonationAuditRecords.AsNoTracking().CountAsync()).Should().Be(1);
        (await verifyDb.AiEvaluationHistories.AsNoTracking().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Given_AdminSeeder_When_RunInProductionOrWithStudentOrRecruiterEmail_Then_RespectsEnvironmentAndRoleIsolation()
    {
        // Arrange
        using var database = new TempProductionSqliteDatabase();
        using var host = new ProductionHostFactory(database.ConnectionString);
        using var client = host.CreateClient();
        await SeedStudentAccountAsync(host, "Existing Student", "existing-student@example.test");
        await SeedRecruiterAccountAsync(host, "existing-recruiter@example.test");

        var productionConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:Admin:Email"] = "prod-admin@example.test",
                ["Seed:Admin:Password"] = AdminPassword
            })
            .Build();
        var studentConflictConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:Admin:Email"] = "existing-student@example.test",
                ["Seed:Admin:Password"] = AdminPassword
            })
            .Build();
        var recruiterConflictConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:Admin:Email"] = "existing-recruiter@example.test",
                ["Seed:Admin:Password"] = AdminPassword
            })
            .Build();

        // Act
        await AdminSeeder.SeedAsync(host.Services, productionConfig, new StubHostEnvironment("Production"));
        var studentConflictAct = async () =>
            await AdminSeeder.SeedAsync(host.Services, studentConflictConfig, new StubHostEnvironment("Testing"));
        var recruiterConflictAct = async () =>
            await AdminSeeder.SeedAsync(host.Services, recruiterConflictConfig, new StubHostEnvironment("Testing"));

        // Assert
        await studentConflictAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*student account*");
        await recruiterConflictAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*recruiter account*");

        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        (await users.FindByEmailAsync("prod-admin@example.test")).Should().BeNull();
    }

    private static async Task<(Guid UserId, Guid StudentId)> SeedStudentAccountAsync(
        WebApplicationFactory<Program> factory,
        string fullName,
        string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        if (!await roles.RoleExistsAsync(ImpersonationSecurityConstants.StudentRole))
        {
            await roles.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = ImpersonationSecurityConstants.StudentRole
            });
        }

        var student = new Student(Guid.NewGuid(), fullName, email);
        db.Students.Add(student);
        await db.SaveChangesAsync();

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = student.Email,
            Email = student.Email,
            StudentId = student.Id
        };
        (await users.CreateAsync(user, AdminPassword)).Succeeded.Should().BeTrue();
        (await users.AddToRoleAsync(user, ImpersonationSecurityConstants.StudentRole)).Succeeded.Should().BeTrue();

        return (user.Id, student.Id);
    }

    private static async Task SeedRecruiterAccountAsync(
        WebApplicationFactory<Program> factory,
        string email)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        if (!await roles.RoleExistsAsync(ImpersonationSecurityConstants.RecruiterRole))
        {
            await roles.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = ImpersonationSecurityConstants.RecruiterRole
            });
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            RecruiterId = Guid.NewGuid()
        };
        (await users.CreateAsync(user, AdminPassword)).Succeeded.Should().BeTrue();
        (await users.AddToRoleAsync(user, ImpersonationSecurityConstants.RecruiterRole)).Succeeded.Should().BeTrue();
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static async Task<IReadOnlyList<(string Type, string Name, string? Sql)>> QuerySchemaObjectsAsync(
        InternHubDbContext db)
    {
        var results = new List<(string Type, string Name, string? Sql)>();
        await db.Database.OpenConnectionAsync();
        try
        {
            var connection = db.Database.GetDbConnection();
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT type, name, sql
                FROM sqlite_master
                WHERE type IN ('table', 'index')
                ORDER BY type, name;
                """;
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                results.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2)));
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        return results;
    }

    private sealed class ProductionHostFactory(
        string connectionString,
        string? adminEmail = null,
        string? adminPassword = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");

            if (adminEmail is not null && adminPassword is not null)
            {
                builder.UseSetting("Seed:Admin:Email", adminEmail);
                builder.UseSetting("Seed:Admin:Password", adminPassword);
            }

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<InternHubDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<InternHubDbContext>>();
                services.AddDbContext<InternHubDbContext>(options =>
                    options.UseSqlite(connectionString));
            });
        }
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "InternHub.Api";
        public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TempProductionSqliteDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"internhub-impersonation-prod-{Guid.NewGuid():N}.db");

        public string ConnectionString => $"Data Source={_path};Pooling=False";

        public InternHubDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<InternHubDbContext>()
                .UseSqlite(ConnectionString)
                .Options;
            return new InternHubDbContext(options);
        }

        public void Dispose()
        {
            foreach (var file in new[] { _path, $"{_path}-wal", $"{_path}-shm" })
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
        }
    }
}
