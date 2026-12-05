using InternHub.Api.Domain.Common;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Notifications;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Domain.Students;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Persistence;

public sealed class InternHubDbContext(DbContextOptions<InternHubDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IUnitOfWork
{
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<InternshipCandidacy> InternshipCandidacies => Set<InternshipCandidacy>();
    public DbSet<NotificationOutboxEntry> NotificationOutboxEntries => Set<NotificationOutboxEntry>();
    public DbSet<AiEvaluationHistory> AiEvaluationHistories => Set<AiEvaluationHistory>();
    public DbSet<ImpersonationSession> ImpersonationSessions => Set<ImpersonationSession>();
    public DbSet<ImpersonationAuditRecord> ImpersonationAuditRecords => Set<ImpersonationAuditRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new StudentConfiguration());
        modelBuilder.ApplyConfiguration(new OfferConfiguration());
        modelBuilder.ApplyConfiguration(new InternshipCandidacyConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationOutboxEntryConfiguration());
        modelBuilder.ApplyConfiguration(new AiEvaluationHistoryConfiguration());
        modelBuilder.ApplyConfiguration(new ImpersonationSessionConfiguration());
        modelBuilder.ApplyConfiguration(new ImpersonationAuditRecordConfiguration());
    }
}
