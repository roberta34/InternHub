using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Api.Infrastructure.AI.History;

public static class AiEvaluationHistoryCleanupServiceCollectionExtensions
{
    public static IServiceCollection AddAiEvaluationHistoryExpirationCleanup(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        var cleanupEnabled = configuration.GetValue<bool>(
            $"{AiEvaluationHistoryCleanupOptions.SectionName}:Enabled");

        var options = services.AddOptions<AiEvaluationHistoryCleanupOptions>()
            .Bind(configuration.GetSection(AiEvaluationHistoryCleanupOptions.SectionName));

        if (cleanupEnabled)
        {
            options.Validate(
                    configuredOptions => configuredOptions.IntervalSeconds > 0 &&
                                         configuredOptions.IntervalSeconds <=
                                         AiEvaluationHistoryCleanupOptions.MaximumIntervalSeconds,
                    $"AI history cleanup interval must be between 1 and {AiEvaluationHistoryCleanupOptions.MaximumIntervalSeconds} seconds.")
                .ValidateOnStart();
            services.AddHostedService<AiEvaluationHistoryExpirationCleanupWorker>();
        }

        return services;
    }
}
