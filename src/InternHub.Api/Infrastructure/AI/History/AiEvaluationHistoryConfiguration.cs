using System.Text.Json;
using InternHub.Api.Domain.AIHistory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class AiEvaluationHistoryConfiguration
    : IEntityTypeConfiguration<AiEvaluationHistory>
{
    private static readonly ValueConverter<IReadOnlyList<string>, string> SkillListConverter =
        new(
            skills => JsonSerializer.Serialize(skills, (JsonSerializerOptions?)null),
            json => JsonSerializer.Deserialize<List<string>>(
                json,
                (JsonSerializerOptions?)null) ?? new List<string>());

    private static readonly ValueComparer<IReadOnlyList<string>> SkillListComparer =
        new(
            (left, right) => left == null
                ? right == null
                : right != null && left.SequenceEqual(right),
            skills => skills == null
                ? 0
                : skills.Aggregate(
                    0,
                    (hash, skill) => HashCode.Combine(hash, skill.GetHashCode())),
            skills => skills == null
                ? Array.Empty<string>()
                : skills.ToArray());

    public void Configure(EntityTypeBuilder<AiEvaluationHistory> builder)
    {
        builder.ToTable("AiEvaluationHistories");
        builder.HasKey(history => history.Id);

        builder.Property(history => history.Id)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(history => history.StudentId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(history => history.OfferId)
            .HasConversion<string>()
            .IsRequired();

        builder.Property(history => history.Provider)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(history => history.PromptVersion)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(history => history.CvFingerprint)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(history => history.KeyVersion)
            .IsRequired();

        builder.Property(history => history.MatchedSkillsNormalized)
            .HasConversion(SkillListConverter)
            .HasColumnType("TEXT")
            .Metadata.SetValueComparer(SkillListComparer);

        builder.Property(history => history.MatchedSkillsNormalized)
            .IsRequired();

        builder.Property(history => history.MissingSkillsNormalized)
            .HasConversion(SkillListConverter)
            .HasColumnType("TEXT")
            .Metadata.SetValueComparer(SkillListComparer);

        builder.Property(history => history.MissingSkillsNormalized)
            .IsRequired();

        builder.Property(history => history.EvaluatedAtUtc)
            .IsRequired();

        builder.Property(history => history.ExpiresAtUtc)
            .IsRequired();

        builder.Property(history => history.ConsentVersion)
            .HasMaxLength(100)
            .IsRequired();

        builder.HasIndex(history => new
        {
            history.StudentId,
            history.EvaluatedAtUtc
        });

        builder.HasIndex(history => history.ExpiresAtUtc);
    }
}
