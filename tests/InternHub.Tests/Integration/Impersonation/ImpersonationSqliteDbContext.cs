using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Integration.Impersonation;

public sealed class ImpersonationSqliteDbContext(
    DbContextOptions<ImpersonationSqliteDbContext> options) : DbContext(options)
{
    public DbSet<ImpersonationSession> ImpersonationSessions => Set<ImpersonationSession>();

    public DbSet<ImpersonationAuditRecord> ImpersonationAuditRecords => Set<ImpersonationAuditRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new ImpersonationSessionConfiguration());
        modelBuilder.ApplyConfiguration(new ImpersonationAuditRecordConfiguration());
    }
}
