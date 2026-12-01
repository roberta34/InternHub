using System.Security.Claims;
using System.Text.Encodings.Web;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.AIInsights;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Integration.AIInsights;

/// <summary>
/// Host minimal: autentificare de test pe claims, autorizare, TimeProvider fix, InternHubDbContext pe o conexiune
/// SQLite noua in memorie si doar modulul AI Insights. Nu porneste Program.cs.
/// </summary>
internal sealed class AiInsightsTestHost : IAsyncDisposable
{
    public const string SchemeName = "AiInsightsTest";

    private readonly WebApplication _application;
    private readonly SqliteConnection _connection;

    private AiInsightsTestHost(WebApplication application, SqliteConnection connection)
    {
        _application = application;
        _connection = connection;
        Client = application.GetTestClient();
    }

    public HttpClient Client { get; }

    public async Task SeedHistoryAsync(IEnumerable<AiEvaluationHistory> histories)
    {
        using var scope = _application.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        db.AiEvaluationHistories.AddRange(histories);
        await db.SaveChangesAsync();
    }

    public static Claim[] Recruiter() =>
    [
        new(ClaimTypes.Role, "Recruiter"),
        new("recruiter_id", "bbbbbbbb-0000-0000-0000-000000000001")
    ];

    public static Claim[] RecruiterWithRoleClaim() =>
    [
        new("role", "Recruiter"),
        new("recruiter_id", "bbbbbbbb-0000-0000-0000-000000000002")
    ];

    public static Claim[] Student() =>
    [
        new(ClaimTypes.Role, "Student"),
        new("student_id", "cccccccc-0000-0000-0000-000000000001")
    ];

    public static async Task<AiInsightsTestHost> StartAsync(
        IReadOnlyList<Claim>? claims,
        DateTimeOffset utcNow,
        Action<IServiceCollection>? configureServices = null,
        IReadOnlyDictionary<string, string?>? configuration = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(
            configuration ?? new Dictionary<string, string?>());

        builder.Services.AddSingleton(new TestCaller(claims));
        builder.Services
            .AddAuthentication(SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestCallerAuthenticationHandler>(SchemeName, _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<TimeProvider>(new FixedTimeProvider(utcNow));

        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        builder.Services.AddDbContext<InternHubDbContext>(options => options.UseSqlite(connection));

        var module = new AIInsightsModule();
        module.RegisterServices(builder.Services);
        configureServices?.Invoke(builder.Services);

        try
        {
            var application = builder.Build();
            application.UseAuthentication();
            application.UseAuthorization();
            module.MapEndpoints(application.MapV1());

            using (var scope = application.Services.CreateScope())
            {
                scope.ServiceProvider.GetRequiredService<InternHubDbContext>().Database.EnsureCreated();
            }

            await application.StartAsync();
            return new AiInsightsTestHost(application, connection);
        }
        catch
        {
            // daca host-ul nu porneste (ex. optiuni invalide), conexiunea nu trebuie sa ramana deschisa
            connection.Dispose();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _application.StopAsync();
        await _application.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private sealed record TestCaller(IReadOnlyList<Claim>? Claims);

    private sealed class TestCallerAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestCaller caller) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (caller.Claims is null)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity(caller.Claims, SchemeName));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }
}
