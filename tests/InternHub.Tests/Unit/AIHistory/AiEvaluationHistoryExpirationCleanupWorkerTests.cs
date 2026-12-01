using System.Runtime.CompilerServices;
using FluentAssertions;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class AiEvaluationHistoryExpirationCleanupWorkerTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task GivenCleanupTick_WhenWorkerRuns_ThenDeletesExpiredHistoryInADisposedScope()
    {
        // Arrange
        var probe = new CleanupProbe();
        using var provider = CreateProvider(probe);
        var timeProvider = new ManualTimeProvider();
        var worker = CreateWorker(provider.GetRequiredService<IServiceScopeFactory>(), timeProvider);

        // Act
        await worker.StartAsync(CancellationToken.None);
        await timeProvider.TimerCreated.Task.WaitAsync(TestTimeout);
        timeProvider.Tick();
        await probe.FirstCleanup.Task.WaitAsync(TestTimeout);
        await worker.StopAsync(CancellationToken.None);

        // Assert
        probe.InvocationCount.Should().Be(1);
        probe.ScopeDisposalCount.Should().Be(1);
    }

    [Fact]
    public async Task GivenCleanupInProgress_WhenApplicationStops_ThenCancellationCompletesAndDisposesScope()
    {
        // Arrange
        var probe = new CleanupProbe
        {
            HoldCleanup = true
        };
        using var provider = CreateProvider(probe);
        var timeProvider = new ManualTimeProvider();
        var worker = CreateWorker(provider.GetRequiredService<IServiceScopeFactory>(), timeProvider);

        // Act
        await worker.StartAsync(CancellationToken.None);
        await timeProvider.TimerCreated.Task.WaitAsync(TestTimeout);
        timeProvider.Tick();
        await probe.FirstCleanup.Task.WaitAsync(TestTimeout);
        await worker.StopAsync(CancellationToken.None);

        // Assert
        probe.InvocationCount.Should().Be(1);
        probe.ScopeDisposalCount.Should().Be(1);
        probe.ActiveCleanupCount.Should().Be(0);
        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public async Task GivenTransientSqliteFailure_WhenCleanupRuns_ThenLogsSafelyAndRetriesOnNextTick()
    {
        // Arrange
        var probe = new CleanupProbe
        {
            Failure = CreateSqliteException()
        };
        using var provider = CreateProvider(probe);
        var timeProvider = new ManualTimeProvider();
        var logger = new RecordingLogger<AiEvaluationHistoryExpirationCleanupWorker>();
        var worker = CreateWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            timeProvider,
            logger);

        // Act
        await worker.StartAsync(CancellationToken.None);
        await timeProvider.TimerCreated.Task.WaitAsync(TestTimeout);
        timeProvider.Tick();
        await logger.FirstLog.Task.WaitAsync(TestTimeout);
        probe.Failure = null;
        timeProvider.Tick();
        await probe.SecondCleanup.Task.WaitAsync(TestTimeout);
        await worker.StopAsync(CancellationToken.None);

        // Assert
        probe.InvocationCount.Should().Be(2);
        logger.Entries.Should().ContainSingle()
            .Which.Message.Should().Contain("SQLite error code");
        logger.Entries.Should().OnlyContain(entry => entry.Exception == null);
    }

    [Fact]
    public async Task GivenPendingCleanup_WhenAnotherTickArrives_ThenCleanupDoesNotOverlap()
    {
        // Arrange
        var probe = new CleanupProbe
        {
            HoldCleanup = true
        };
        using var provider = CreateProvider(probe);
        var timeProvider = new ManualTimeProvider();
        var worker = CreateWorker(provider.GetRequiredService<IServiceScopeFactory>(), timeProvider);

        // Act
        await worker.StartAsync(CancellationToken.None);
        await timeProvider.TimerCreated.Task.WaitAsync(TestTimeout);
        timeProvider.Tick();
        await probe.FirstCleanup.Task.WaitAsync(TestTimeout);
        timeProvider.Tick();
        var callsWhileBlocked = probe.InvocationCount;
        probe.ReleaseCleanup.TrySetResult(true);
        await worker.StopAsync(CancellationToken.None);

        // Assert
        callsWhileBlocked.Should().Be(1);
        probe.MaximumConcurrentCleanupCount.Should().Be(1);
    }

    [Fact]
    public void GivenCleanupRegistrationWithoutEnableSetting_WhenRegisteringServices_ThenWorkerIsNotRegistered()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        // Act
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);

        // Assert
        services.Should().NotContain(descriptor =>
            descriptor.ServiceType == typeof(IHostedService) &&
            descriptor.ImplementationType == typeof(AiEvaluationHistoryExpirationCleanupWorker));
    }

    [Fact]
    public void GivenExplicitEnableSetting_WhenRegisteringServices_ThenWorkerIsRegistered()
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{AiEvaluationHistoryCleanupOptions.SectionName}:Enabled"] = "true"
            })
            .Build();

        // Act
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);

        // Assert
        services.Should().Contain(descriptor =>
            descriptor.ServiceType == typeof(IHostedService) &&
            descriptor.ImplementationType == typeof(AiEvaluationHistoryExpirationCleanupWorker));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(AiEvaluationHistoryCleanupOptions.MaximumIntervalSeconds + 1)]
    public void GivenInvalidInterval_WhenResolvingOptions_ThenValidationFails(int intervalSeconds)
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{AiEvaluationHistoryCleanupOptions.SectionName}:Enabled"] = "true",
                [$"{AiEvaluationHistoryCleanupOptions.SectionName}:IntervalSeconds"] =
                    intervalSeconds.ToString()
            })
            .Build();
        services.AddAiEvaluationHistoryExpirationCleanup(configuration);
        using var provider = services.BuildServiceProvider();

        // Act
        var action = () => provider.GetRequiredService<IOptions<AiEvaluationHistoryCleanupOptions>>().Value;

        // Assert
        action.Should().Throw<OptionsValidationException>();
    }

    private static ServiceProvider CreateProvider(CleanupProbe probe)
    {
        var services = new ServiceCollection();
        services.AddScoped<IAiEvaluationHistoryRepository>(
            _ => new ProbeHistoryRepository(probe));
        return services.BuildServiceProvider();
    }

    private static AiEvaluationHistoryExpirationCleanupWorker CreateWorker(
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        RecordingLogger<AiEvaluationHistoryExpirationCleanupWorker>? logger = null) =>
        new(
            scopeFactory,
            Options.Create(new AiEvaluationHistoryCleanupOptions
            {
                IntervalSeconds = 60
            }),
            timeProvider,
            logger ?? new RecordingLogger<AiEvaluationHistoryExpirationCleanupWorker>());

    private static SqliteException CreateSqliteException()
        => (SqliteException)RuntimeHelpers.GetUninitializedObject(typeof(SqliteException));

    private sealed class CleanupProbe
    {
        private readonly object _sync = new();
        private int _activeCleanupCount;

        public TaskCompletionSource<bool> FirstCleanup { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> SecondCleanup { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> ReleaseCleanup { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int InvocationCount { get; private set; }
        public int ScopeDisposalCount { get; private set; }
        public int ActiveCleanupCount
        {
            get
            {
                lock (_sync)
                {
                    return _activeCleanupCount;
                }
            }
        }
        public int MaximumConcurrentCleanupCount { get; private set; }
        public bool HoldCleanup { get; init; }
        public Exception? Failure { get; set; }

        public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
        {
            int invocation;

            lock (_sync)
            {
                invocation = ++InvocationCount;
                _activeCleanupCount++;
                MaximumConcurrentCleanupCount =
                    Math.Max(MaximumConcurrentCleanupCount, _activeCleanupCount);
            }

            if (invocation == 1)
            {
                FirstCleanup.TrySetResult(true);
            }

            if (invocation == 2)
            {
                SecondCleanup.TrySetResult(true);
            }

            try
            {
                if (Failure is not null)
                {
                    throw Failure;
                }

                if (HoldCleanup)
                {
                    await ReleaseCleanup.Task.WaitAsync(cancellationToken);
                }

                return 1;
            }
            finally
            {
                lock (_sync)
                {
                    _activeCleanupCount--;
                }
            }
        }

        public void ScopeDisposed()
        {
            lock (_sync)
            {
                ScopeDisposalCount++;
            }
        }
    }

    private sealed class ProbeHistoryRepository(CleanupProbe probe)
        : IAiEvaluationHistoryRepository, IAsyncDisposable
    {
        public Task<bool> AddAsync(
            AiEvaluationHistory history,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<IReadOnlyList<AiEvaluationHistory>> GetByStudentAsync(
            Guid studentId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AiEvaluationHistory>>([]);

        public Task<int> DeleteByStudentAsync(
            Guid studentId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default) =>
            probe.DeleteExpiredAsync(cancellationToken);

        public ValueTask DisposeAsync()
        {
            probe.ScopeDisposed();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private ManualTimer? _timer;
        public TaskCompletionSource<bool> TimerCreated { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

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

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];
        public TaskCompletionSource<bool> FirstLog { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull =>
            NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
            FirstLog.TrySetResult(true);
        }
    }

    private sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

    private sealed class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
