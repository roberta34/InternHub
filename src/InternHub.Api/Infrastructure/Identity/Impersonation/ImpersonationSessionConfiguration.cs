using InternHub.Api.Features.SupportImpersonation.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class ImpersonationSessionConfiguration
    : IEntityTypeConfiguration<ImpersonationSession>
{
    public void Configure(EntityTypeBuilder<ImpersonationSession> builder)
    {
        builder.ToTable("ImpersonationSessions");
        builder.HasKey(session => session.Id);

        builder.Property(session => session.Id)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(session => session.OpaqueSessionId)
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(session => session.ActorId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(session => session.SubjectId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(session => session.SubjectStudentId)
            .HasConversion<string>();

        builder.Property(session => session.Reason)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(session => session.CreatedAtUtc)
            .HasConversion(
                value => value,
                value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
            .IsRequired();

        builder.Property(session => session.ExpiresAtUtc)
            .HasConversion(
                value => value,
                value => DateTime.SpecifyKind(value, DateTimeKind.Utc))
            .IsRequired();

        builder.Property(session => session.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(session => session.EndedAtUtc)
            .HasConversion(
                value => value,
                value => value.HasValue
                    ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
                    : null);

        builder.Property(session => session.RevocationReason)
            .HasMaxLength(500);

        builder.Property(session => session.Version)
            .IsConcurrencyToken()
            .IsRequired();

        builder.HasIndex(session => session.OpaqueSessionId)
            .IsUnique()
            .HasDatabaseName("IX_ImpersonationSessions_OpaqueSessionId");

        builder.HasIndex(session => session.ActorId)
            .IsUnique()
            .HasFilter("[Status] = 'Active'")
            .HasDatabaseName("IX_ImpersonationSessions_ActorId_Active");

        builder.HasIndex(session => new { session.ActorId, session.Status })
            .HasDatabaseName("IX_ImpersonationSessions_ActorId_Status");

        builder.HasIndex(session => session.ExpiresAtUtc)
            .HasDatabaseName("IX_ImpersonationSessions_ExpiresAtUtc");
    }
}
