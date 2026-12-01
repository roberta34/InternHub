using InternHub.Api.Features.SupportImpersonation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class ImpersonationAuditRecordConfiguration
    : IEntityTypeConfiguration<ImpersonationAuditRecord>
{
    public void Configure(EntityTypeBuilder<ImpersonationAuditRecord> builder)
    {
        builder.ToTable("ImpersonationAuditRecords");
        builder.HasKey(record => record.Id);

        builder.Property(record => record.Id)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(record => record.ActorId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(record => record.SubjectId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(record => record.ImpersonationSessionId)
            .HasConversion<string>();

        builder.Property(record => record.Action)
            .HasMaxLength(ImpersonationAuditRecord.MaxActionLength)
            .IsRequired();

        builder.Property(record => record.Reason)
            .HasMaxLength(ImpersonationAuditRecord.MaxReasonLength)
            .IsRequired();

        builder.Property(record => record.Outcome)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(record => record.OccurredAtUtc)
            .HasConversion(
                value => value,
                value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
            .IsRequired();

        builder.HasIndex(record => record.ImpersonationSessionId)
            .HasDatabaseName("IX_ImpersonationAuditRecords_ImpersonationSessionId");

        builder.HasIndex(record => new { record.ActorId, record.OccurredAtUtc })
            .HasDatabaseName("IX_ImpersonationAuditRecords_ActorId_OccurredAtUtc");

        builder.HasIndex(record => new { record.SubjectId, record.OccurredAtUtc })
            .HasDatabaseName("IX_ImpersonationAuditRecords_SubjectId_OccurredAtUtc");

        builder.HasIndex(record => record.OccurredAtUtc)
            .HasDatabaseName("IX_ImpersonationAuditRecords_OccurredAtUtc");
    }
}
