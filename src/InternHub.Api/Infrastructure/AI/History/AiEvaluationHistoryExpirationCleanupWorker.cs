using Microsoft.Data.Sqlite;
using InternHub.Api.Domain.AIHistory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationHistoryExpirationCleanupWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AiEvaluationHistoryCleanupOptions> options,
    TimeProvider timeProvider,
    ILogger<AiEvaluationHistoryExpirationCleanupWorker> logger) : BackgroundService
{
    private readonly TimeSpan _interval =
        TimeSpan.FromSeconds(options.Value.IntervalSeconds);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await DeleteExpiredHistoryAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task DeleteExpiredHistoryAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider
                .GetRequiredService<IAiEvaluationHistoryRepository>();

            await repository.DeleteExpiredAsync(cancellationToken);
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(
                "AI history expiration cleanup failed with SQLite error code {SqliteErrorCode}; it will retry at the next interval.",
                exception.SqliteErrorCode);
        }
    }
}
