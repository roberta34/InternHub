using Microsoft.Extensions.Configuration;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class ConfiguredAiEvaluationHistoryRetentionPolicy
    : IAiEvaluationHistoryRetentionPolicy
{
    private const string RetentionDaysConfigurationKey = "AIHistory:Retention:Days";
    private readonly Lazy<int> _retentionDays;

    public ConfiguredAiEvaluationHistoryRetentionPolicy(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _retentionDays = new Lazy<int>(
            () => ReadRetentionDays(configuration),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public DateTime CalculateExpiration(DateTime evaluatedAtUtc)
    {
        if (evaluatedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "Evaluation time must be UTC.",
                nameof(evaluatedAtUtc));
        }

        try
        {
            return evaluatedAtUtc.AddDays(_retentionDays.Value);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(
                nameof(evaluatedAtUtc),
                evaluatedAtUtc,
                "The configured AI history retention period exceeds the supported date range.");
        }
    }

    private static int ReadRetentionDays(IConfiguration configuration)
    {
        var value = configuration[RetentionDaysConfigurationKey];

        if (!int.TryParse(value, out var retentionDays) || retentionDays <= 0)
        {
            throw new InvalidOperationException(
                "AI history retention must be configured as a positive number of days.");
        }

        return retentionDays;
    }
}
