using System.Net.Http.Headers;
using System.Net.Http.Json;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Text.Encodings.Web;

namespace InternHub.Tests.Integration.Infrastructure;

public sealed class InternHubSqliteFactory : WebApplicationFactory<Program>
{
    public static readonly Guid RecruiterId =
        Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly SqliteConnection _connection;
    private readonly TimeProvider _timeProvider;
    private readonly bool _useSeparateConnections;
    private readonly string? _sharedMemoryConnectionString;
    private readonly Action<IServiceCollection>? _configureTestServices;
    private readonly AuthenticationMode _authenticationMode;
    private readonly SimulatedIdentity _identity;
    private readonly string? _sqliteConnectionString;

    public InternHubSqliteFactory(
        TimeProvider? timeProvider = null,
        bool useSeparateConnections = false,
        Action<IServiceCollection>? configureTestServices = null,
        bool authenticateRecruiter = true,
        Guid? recruiterId = null,
        Guid? studentId = null,
        string? sqliteConnectionString = null,
        AuthenticationMode authenticationMode = AuthenticationMode.Simulated,
        SimulatedIdentity? identity = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _useSeparateConnections = useSeparateConnections;
        _configureTestServices = configureTestServices;
        _authenticationMode = authenticationMode;
        var legacyRecruiterId = recruiterId ?? RecruiterId;
        _identity = identity ?? (!authenticateRecruiter
            ? SimulatedIdentity.Anonymous
            : studentId is Guid legacyStudentId
                ? SimulatedIdentity.Student(legacyStudentId, legacyStudentId)
                : SimulatedIdentity.Recruiter(legacyRecruiterId, legacyRecruiterId));
        _sqliteConnectionString = sqliteConnectionString;
        _sharedMemoryConnectionString = useSeparateConnections
            ? new SqliteConnectionStringBuilder
            {
                DataSource = $"InternHub-{Guid.NewGuid():N}",
                Mode = SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared,
                DefaultTimeout = 1,
                Pooling = false
            }.ToString()
            : null;
        _connection = new SqliteConnection(
            _sharedMemoryConnectionString ?? "Data Source=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<InternHubDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<InternHubDbContext>>();
            services.AddDbContext<InternHubDbContext>(options =>
            {
                if (_sqliteConnectionString is not null)
                {
                    options.UseSqlite(_sqliteConnectionString);
                }
                else if (_useSeparateConnections)
                {
                    options.UseSqlite(_sharedMemoryConnectionString!);
                }
                else
                {
                    options.UseSqlite(_connection);
                }
            });
            services.RemoveAll<TimeProvider>();
            services.AddSingleton(_timeProvider);
            if (_authenticationMode == AuthenticationMode.Simulated)
            {
                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>("Test", _ => { });
                services.AddSingleton(_identity);
            }

            _configureTestServices?.Invoke(services);
        });
    }

    public async Task<AccountCredentials> CreateAccountAsync(
        string role, Guid? studentId = null, Guid? recruiterId = null)
    {
        using var scope = Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (!await roles.RoleExistsAsync(role))
        {
            EnsureSucceeded(await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.NewGuid() }));
        }

        var accountId = Guid.NewGuid();
        var email = $"account-{accountId:N}@example.test";
        const string password = "InternHub#Test2027";
        var account = new ApplicationUser
        {
            Id = accountId,
            Email = email,
            UserName = email,
            StudentId = studentId,
            RecruiterId = recruiterId
        };
        EnsureSucceeded(await users.CreateAsync(account, password));
        EnsureSucceeded(await users.AddToRoleAsync(account, role));
        return new AccountCredentials(accountId, email, password);
    }

    public async Task<HttpClient> LoginAsync(string email, string password)
    {
        using var loginClient = CreateClient();
        using var response = await loginClient.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<AccessTokenResponse>()
            ?? throw new InvalidOperationException("Login did not return an access token.");

        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(token.TokenType, token.AccessToken);
        return client;
    }

    public async Task SeedAsync(Action<InternHubDbContext> seed)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        seed(db);
        await db.SaveChangesAsync();
    }

    public async Task<TResult> VerifyAsync<TEntity, TResult>(Func<IQueryable<TEntity>, Task<TResult>> read)
        where TEntity : class
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await read(db.Set<TEntity>().AsNoTracking());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not set up test identity: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    public enum AuthenticationMode
    {
        Simulated,
        RealBearer
    }

    public sealed record AccountCredentials(Guid AccountId, string Email, string Password);

    public sealed record SimulatedIdentity
    {
        private SimulatedIdentity(string? role, Guid? accountId, Guid? studentId = null, Guid? recruiterId = null)
        {
            Role = role;
            AccountId = accountId;
            StudentId = studentId;
            RecruiterId = recruiterId;
        }

        public string? Role { get; }
        public Guid? AccountId { get; }
        public Guid? StudentId { get; }
        public Guid? RecruiterId { get; }

        public static SimulatedIdentity Anonymous { get; } = new(null, null);

        public static SimulatedIdentity Student(Guid studentId, Guid? accountId = null) =>
            new("Student", accountId ?? Guid.NewGuid(), studentId: studentId);

        public static SimulatedIdentity Recruiter(Guid recruiterId, Guid? accountId = null) =>
            new("Recruiter", accountId ?? Guid.NewGuid(), recruiterId: recruiterId);

        public static SimulatedIdentity Admin(Guid? accountId = null) =>
            new("Admin", accountId ?? Guid.NewGuid());
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        SimulatedIdentity authentication)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (authentication.AccountId is not Guid accountId || authentication.Role is not { } role)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, accountId.ToString("D")),
                new("sub", accountId.ToString("D")),
                new("role", role)
            };
            if (authentication.StudentId is Guid studentId)
            {
                claims.Add(new Claim("student_id", studentId.ToString("D")));
            }

            if (authentication.RecruiterId is Guid recruiterId)
            {
                claims.Add(new Claim("recruiter_id", recruiterId.ToString("D")));
            }

            var identity = new ClaimsIdentity(claims, Scheme.Name, ClaimTypes.Name, "role");
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, Scheme.Name);

            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
