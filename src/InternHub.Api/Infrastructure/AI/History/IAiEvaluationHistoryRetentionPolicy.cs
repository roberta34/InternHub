namespace InternHub.Api.Infrastructure.AI.History;

public interface IAiEvaluationHistoryRetentionPolicy
{
    DateTime CalculateExpiration(DateTime evaluatedAtUtc);
}
