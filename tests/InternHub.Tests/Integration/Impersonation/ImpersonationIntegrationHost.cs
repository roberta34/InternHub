using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Unit.Impersonation.Fakes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Integration.Impersonation;

internal sealed class ImpersonationIntegrationHost : IDisposable
{
    public const string DefaultPassword = "Strong#Password2027!";
    private const string ClaimsSchemeName = "ImpersonationTestClaims";

    private readonly SqliteConnection? _impersonationConnection;
    private readonly string? _tempImpersonationDbPath;
    private readonly InternHubSqliteFactory _factory;

    public ImpersonationIntegrationHost(
        DateTime? initialUtc = null,
        IReadOnlyList<Claim>? overrideCallerClaims = null,
        Action<IServiceCollection>? configureExtraServices = null,
        bool useFileBackedConcurrencyDb = false,
        string? externalMainConnectionString = null,
        string? externalImpersonationConnectionString = null)
    {
        Clock = new ControllableTimeProvider(initialUtc ?? new DateTime(2027, 5, 10, 12, 0, 0, DateTimeKind.Utc));
        Logs = new LogCollector();

        string? fileConnectionString = externalImpersonationConnectionString;
        if (fileConnectionString is not null)
        {
            _impersonationConnection = null;
        }
        else if (useFileBackedConcurrencyDb)
        {
            _tempImpersonationDbPath = Path.Combine(
                Path.GetTempPath(),
                $"internhub-impersonation-http-{Guid.NewGuid():N}.db");
            fileConnectionString = $"Data Source={_tempImpersonationDbPath};Default Timeout=2;Pooling=False";
            _impersonationConnection = new SqliteConnection(fileConnectionString);
            _impersonationConnection.Open();
        }
        else
        {
            _impersonationConnection = new SqliteConnection("Data Source=:memory:");
            _impersonationConnection.Open();
        }

        _factory = new InternHubSqliteFactory(
            timeProvider: Clock,
            useSeparateConnections: useFileBackedConcurrencyDb && externalMainConnectionString is null,
            authenticateRecruiter: false,
            sqliteConnectionString: externalMainConnectionString,
            configureTestServices: services =>
            {
                services.AddDbContext<ImpersonationSqliteDbContext>(options =>
                {
                    if (fileConnectionString is not null)
                    {
                        options.UseSqlite(fileConnectionString);
                    }
                    else
                    {
                        options.UseSqlite(_impersonationConnection!);
                    }
                });
                services.AddSupportImpersonationEfCorePersistence<ImpersonationSqliteDbContext>();

                services.AddSingleton<ILoggerProvider>(Logs);
                services.AddLogging(builder => builder.AddFilter<LogCollector>(_ => true));

                if (overrideCallerClaims is not null)
                {
                    services.AddSingleton(new OverrideClaimsHolder(overrideCallerClaims));
                    services.AddAuthentication(ClaimsSchemeName)
                        .AddScheme<AuthenticationSchemeOptions, OverrideClaimsAuthHandler>(
                            ClaimsSchemeName,
                            _ => { });
                }
                else
                {
                    services.AddAuthentication(IdentityConstants.BearerScheme);
                }

                configureExtraServices?.Invoke(services);
            });

        EnsureImpersonationSchema();
    }

    public ControllableTimeProvider Clock { get; }

    public LogCollector Logs { get; }

    public HttpClient CreateClient() => _factory.CreateClient();

    public async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password = DefaultPassword)
    {
        var client = _factory.CreateClient();
        var token = await LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task<string> LoginAsync(HttpClient client, string email, string password = DefaultPassword)
    {
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    public async Task<SeededAccount> SeedAdminAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        await EnsureRoleAsync(roles, ImpersonationSecurityConstants.AdminRole);

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email
        };

        var created = await users.CreateAsync(user, DefaultPassword);
        created.Succeeded.Should().BeTrue();
        var roleResult = await users.AddToRoleAsync(user, ImpersonationSecurityConstants.AdminRole);
        roleResult.Succeeded.Should().BeTrue();

        return new SeededAccount(user.Id, StudentId: null, RecruiterId: null, email);
    }

    public async Task<SeededAccount> SeedStudentAsync(string fullName, string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        await EnsureRoleAsync(roles, ImpersonationSecurityConstants.StudentRole);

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

        var created = await users.CreateAsync(user, DefaultPassword);
        created.Succeeded.Should().BeTrue();
        var roleResult = await users.AddToRoleAsync(user, ImpersonationSecurityConstants.StudentRole);
        roleResult.Succeeded.Should().BeTrue();

        return new SeededAccount(user.Id, student.Id, RecruiterId: null, student.Email);
    }

    public async Task<SeededAccount> SeedRecruiterAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        await EnsureRoleAsync(roles, ImpersonationSecurityConstants.RecruiterRole);

        var recruiterId = Guid.NewGuid();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            RecruiterId = recruiterId
        };

        var created = await users.CreateAsync(user, DefaultPassword);
        created.Succeeded.Should().BeTrue();
        var roleResult = await users.AddToRoleAsync(user, ImpersonationSecurityConstants.RecruiterRole);
        roleResult.Succeeded.Should().BeTrue();

        return new SeededAccount(user.Id, StudentId: null, recruiterId, email);
    }

    public async Task<(Guid OfferId, Guid CandidacyId)> SeedOfferAndCandidacyAsync(
        Guid studentId,
        Guid recruiterId,
        string offerTitle = "Backend Intern",
        string companyName = "Contoso")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var nowUtc = Clock.GetUtcNow().UtcDateTime;

        var offer = new Offer(offerTitle, companyName, "C#, .NET", nowUtc.AddDays(30), 2, recruiterId);
        var candidacy = new InternshipCandidacy(
            Guid.NewGuid(),
            studentId,
            offer.Id,
            nowUtc.AddDays(-1),
            InternshipCandidacyStatus.Submitted);

        db.Offers.Add(offer);
        db.InternshipCandidacies.Add(candidacy);
        await db.SaveChangesAsync();

        return (offer.Id, candidacy.Id);
    }

    public async Task<Guid> SeedOfferAsync(
        Guid recruiterId,
        string offerTitle = "Backend Intern",
        string companyName = "Contoso")
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var nowUtc = Clock.GetUtcNow().UtcDateTime;

        var offer = new Offer(offerTitle, companyName, "C#, .NET", nowUtc.AddDays(30), 2, recruiterId);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();

        return offer.Id;
    }

    public async Task<Student?> ReadStudentAsync(Guid studentId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.Students.AsNoTracking().SingleOrDefaultAsync(student => student.Id == studentId);
    }

    public async Task<int> CountCandidaciesAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.InternshipCandidacies.AsNoTracking().CountAsync();
    }

    public async Task<IReadOnlyList<ImpersonationAuditRecord>> ReadAuditRecordsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ImpersonationSqliteDbContext>();
        return await db.ImpersonationAuditRecords
            .AsNoTracking()
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ImpersonationSession>> ReadSessionsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ImpersonationSqliteDbContext>();
        return await db.ImpersonationSessions
            .AsNoTracking()
            .OrderBy(session => session.CreatedAtUtc)
            .ThenBy(session => session.Id)
            .ToListAsync();
    }

    public void Dispose()
    {
        _factory.Dispose();
        _impersonationConnection?.Dispose();

        if (_tempImpersonationDbPath is not null)
        {
            foreach (var candidate in new[]
                     {
                         _tempImpersonationDbPath,
                         $"{_tempImpersonationDbPath}-wal",
                         $"{_tempImpersonationDbPath}-shm"
                     })
            {
                if (File.Exists(candidate))
                {
                    File.Delete(candidate);
                }
            }
        }
    }

    private void EnsureImpersonationSchema()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ImpersonationSqliteDbContext>();
        db.Database.EnsureCreated();
    }

    private static async Task EnsureRoleAsync(
        RoleManager<IdentityRole<Guid>> roles,
        string roleName)
    {
        if (!await roles.RoleExistsAsync(roleName))
        {
            var result = await roles.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = roleName
            });
            result.Succeeded.Should().BeTrue();
        }
    }

    internal sealed record SeededAccount(
        Guid UserId,
        Guid? StudentId,
        Guid? RecruiterId,
        string Email);

    internal sealed record LogEntry(string Category, string Message);

    internal sealed class LogCollector : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public IReadOnlyList<LogEntry> Entries => _entries.ToArray();

        public ILogger CreateLogger(string categoryName) => new CollectorLogger(categoryName, _entries);

        public void Dispose()
        {
        }

        private sealed class CollectorLogger(
            string categoryName,
            ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                entries.Enqueue(new LogEntry(categoryName, formatter(state, exception)));
            }
        }
    }

    private sealed record OverrideClaimsHolder(IReadOnlyList<Claim> Claims);

    private sealed class OverrideClaimsAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        OverrideClaimsHolder holder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
                holder.Claims,
                ClaimsSchemeName,
                ClaimTypes.Name,
                ImpersonationSecurityConstants.RoleClaimType);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, ClaimsSchemeName)));
        }
    }
}
