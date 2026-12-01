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
        services.AddOptions<AiEvaluationHistoryCleanupOptions>()
            .Bind(configuration.GetSection(AiEvaluationHistoryCleanupOptions.SectionName))
            .Validate(
                options => options.IntervalSeconds > 0 &&
                           options.IntervalSeconds <= AiEvaluationHistoryCleanupOptions.MaximumIntervalSeconds,
                $"AI history cleanup interval must be between 1 and {AiEvaluationHistoryCleanupOptions.MaximumIntervalSeconds} seconds.")
            .ValidateOnStart();

        if (configuration.GetValue<bool>(
                $"{AiEvaluationHistoryCleanupOptions.SectionName}:Enabled"))
        {
            services.AddHostedService<AiEvaluationHistoryExpirationCleanupWorker>();
        }

        return services;
    }
}
