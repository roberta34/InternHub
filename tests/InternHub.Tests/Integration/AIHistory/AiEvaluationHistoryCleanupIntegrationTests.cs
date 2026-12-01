using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Integration.AIHistory;

[Collection("Integration")]
public sealed class AiEvaluationHistoryCleanupIntegrationTests
{
    private static readonly DateTime NowUtc =
        new(2028, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task GivenCleanupEnabled_WhenWorkerTicks_ThenDeletesExpiredRowsUsingScopedSqliteRepository()
    {
        // Arrange
        using var database = new TemporarySqliteDatabase();
        var clock = new ManualTimeProvider(NowUtc);
        var configuration = CreateConfiguration(
            database.ConnectionString,
            enabled: true,
            intervalSeconds: 60);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPersistence(configuration);
        services.AddSingleton<TimeProvider>(clock);
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);
        var cleanupCompleted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        services.RemoveAll<IAiEvaluationHistoryRepository>();
        services.AddScoped<IAiEvaluationHistoryRepository>(serviceProvider =>
            new SignalingHistoryRepository(
                new EfCoreAiEvaluationHistoryRepository(
                    serviceProvider.GetRequiredService<InternHubDbContext>(),
                    serviceProvider.GetRequiredService<TimeProvider>()),
                cleanupCompleted));
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });

        using (var seedScope = provider.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<InternHubDbContext>();
            db.Database.EnsureCreated();
            db.EnsureExistingSqliteSchema();
            db.AiEvaluationHistories.AddRange(
                CreateHistory(NowUtc.AddDays(-31), NowUtc.AddDays(-1)),
                CreateHistory(NowUtc.AddDays(-1), NowUtc.AddDays(1)));
            await db.SaveChangesAsync();
        }

        var worker = provider.GetServices<IHostedService>()
            .OfType<AiEvaluationHistoryExpirationCleanupWorker>()
            .Should().ContainSingle()
            .Which;

        // Act
        await worker.StartAsync(CancellationToken.None);
        await clock.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        clock.Tick();
        await cleanupCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        // Assert
        using var verifyScope = provider.CreateScope();
        var verificationDb = verifyScope.ServiceProvider
            .GetRequiredService<InternHubDbContext>();
        var remaining = await verificationDb.AiEvaluationHistories
            .AsNoTracking()
            .ToListAsync();
        remaining.Should().ContainSingle();
        remaining[0].ExpiresAtUtc.Should().BeAfter(NowUtc);
    }

    [Fact]
    public void GivenCleanupDisabledAndInvalidInterval_WhenRegistering_ThenWorkerIsAbsentAndOptionsDoNotFail()
    {
        // Arrange
        var configuration = CreateConfiguration(
            "Data Source=:memory:",
            enabled: false,
            intervalSeconds: 0);
        var services = new ServiceCollection();
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);

        // Act
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true });
        var workerRegistrations = provider.GetServices<IHostedService>().ToArray();
        var configuredInterval = provider
            .GetRequiredService<IOptions<AiEvaluationHistoryCleanupOptions>>()
            .Value.IntervalSeconds;

        // Assert
        workerRegistrations.Should().BeEmpty();
        configuredInterval.Should().Be(0);
    }

    [Fact]
    public void GivenCleanupEnabledAndInvalidInterval_WhenResolvingWorker_ThenConfigurationValidationFails()
    {
        // Arrange
        var configuration = CreateConfiguration(
            "Data Source=:memory:",
            enabled: true,
            intervalSeconds: 0);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);

        // Act
        using var provider = services.BuildServiceProvider();
        var action = () => provider.GetServices<IHostedService>().ToArray();

        // Assert
        action.Should().Throw<OptionsValidationException>();
    }

    private static IConfiguration CreateConfiguration(
        string connectionString,
        bool enabled,
        int intervalSeconds) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:InternHub"] = connectionString,
                [$"{AiEvaluationHistoryCleanupOptions.SectionName}:Enabled"] =
                    enabled.ToString(),
                [$"{AiEvaluationHistoryCleanupOptions.SectionName}:IntervalSeconds"] =
                    intervalSeconds.ToString()
            })
            .Build();

    private static AiEvaluationHistory CreateHistory(
        DateTime evaluatedAtUtc,
        DateTime expiresAtUtc)
    {
        var result = AiEvaluationHistory.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Baseline",
            "keyword-baseline-v1",
            new string('b', 64),
            1,
            ["C#"],
            ["Docker"],
            evaluatedAtUtc,
            expiresAtUtc,
            "consent-v1");

        result.Status.Should().Be(InternHub.Api.Features.Shared.ResultStatus.Success);
        return result.Value!;
    }

    private sealed class TemporarySqliteDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            $"internhub-ai-history-cleanup-{Guid.NewGuid():N}.db");

        public string ConnectionString => $"Data Source={_path};Pooling=False";

        public void Dispose()
        {
            File.Delete(_path);
            File.Delete($"{_path}-wal");
            File.Delete($"{_path}-shm");
        }
    }

    private sealed class ManualTimeProvider(DateTime nowUtc) : TimeProvider
    {
        private ManualTimer? _timer;

        public TaskCompletionSource<bool> TimerCreated { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override DateTimeOffset GetUtcNow() => new(nowUtc);

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period)
        {
            _timer = new ManualTimer(callback, state);
            TimerCreated.TrySetResult(true);
            return _timer;
        }

        public void Tick() =>
            (_timer ?? throw new InvalidOperationException("The periodic timer was not created."))
                .Fire();
    }

    private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
    {
        private bool _disposed;

        public bool Change(TimeSpan dueTime, TimeSpan period) => !_disposed;

        public void Dispose()
        {
            _disposed = true;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Fire()
        {
            if (!_disposed)
            {
                callback(state);
            }
        }
    }

    private sealed class SignalingHistoryRepository(
        IAiEvaluationHistoryRepository inner,
        TaskCompletionSource<bool> cleanupCompleted) : IAiEvaluationHistoryRepository
    {
        public Task<bool> AddAsync(
            AiEvaluationHistory history,
            CancellationToken cancellationToken = default) =>
            inner.AddAsync(history, cancellationToken);

        public Task<IReadOnlyList<AiEvaluationHistory>> GetByStudentAsync(
            Guid studentId,
            CancellationToken cancellationToken = default) =>
            inner.GetByStudentAsync(studentId, cancellationToken);

        public Task<int> DeleteByStudentAsync(
            Guid studentId,
            CancellationToken cancellationToken = default) =>
            inner.DeleteByStudentAsync(studentId, cancellationToken);

        public async Task<int> DeleteExpiredAsync(
            CancellationToken cancellationToken = default)
        {
            var deleted = await inner.DeleteExpiredAsync(cancellationToken);
            cleanupCompleted.TrySetResult(true);
            return deleted;
        }
    }
}
