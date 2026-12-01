using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Integration.AIHistory;

public sealed class AiHistorySqliteDbContext(
    DbContextOptions<AiHistorySqliteDbContext> options) : DbContext(options)
{
    public DbSet<AiEvaluationHistory> AiEvaluationHistories =>
        Set<AiEvaluationHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AiEvaluationHistoryConfiguration());
    }
}
