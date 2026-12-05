using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Domain.Common;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.InternshipCandidacies.AtomicSubmission;
using InternHub.Domain.Students;
using Microsoft.EntityFrameworkCore;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Infrastructure.Persistence.AtomicSubmission;
using InternHub.Api.Features.InternshipCandidacies.AtomicDecision;
using InternHub.Api.Features.InternshipCandidacies.AtomicWithdrawal;
using InternHub.Api.Features.Notifications.GetRecruiterNotifications;
using InternHub.Api.Infrastructure.Persistence.AtomicDecision;
using InternHub.Api.Infrastructure.Persistence.AtomicWithdrawal;
using InternHub.Api.Infrastructure.Persistence.Notifications;
using InternHub.Api.Infrastructure.AI.History;
using InternHub.Api.Infrastructure.Identity.Impersonation;

namespace InternHub.Api.Infrastructure.Persistence;

public static class PersistenceExtensions
{
    public static void EnsureExistingSqliteSchema(this InternHubDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;

        if (shouldClose)
        {
            connection.Open();
        }

        try
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    SELECT COUNT(*)
                    FROM sqlite_master
                    WHERE type = 'table' AND name = 'Offers';
                    """;
                var offersTableExists = Convert.ToInt32(command.ExecuteScalar()) == 1;

                if (offersTableExists)
                {
                    command.CommandText =
                        """SELECT COUNT(*) FROM pragma_table_info('Offers') WHERE name = 'RecruiterId';""";
                    var recruiterColumnExists = Convert.ToInt32(command.ExecuteScalar()) == 1;

                    if (!recruiterColumnExists)
                    {
                        command.CommandText = "ALTER TABLE Offers ADD COLUMN RecruiterId TEXT;";
                        command.ExecuteNonQuery();
                    }
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    CREATE TABLE IF NOT EXISTS NotificationOutboxEntries (
                        Id TEXT NOT NULL PRIMARY KEY,
                        CandidacyId TEXT NOT NULL,
                        OfferId TEXT NOT NULL,
                        StudentId TEXT NOT NULL,
                        Kind TEXT NOT NULL,
                        OccurredAtUtc TEXT NOT NULL
                    );
                    CREATE UNIQUE INDEX IF NOT EXISTS IX_NotificationOutboxEntries_CandidacyId_Kind
                        ON NotificationOutboxEntries (CandidacyId, Kind);
                    CREATE INDEX IF NOT EXISTS IX_NotificationOutboxEntries_OfferId_OccurredAtUtc
                        ON NotificationOutboxEntries (OfferId, OccurredAtUtc);
                    """;
                command.ExecuteNonQuery();
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    CREATE TABLE IF NOT EXISTS AiEvaluationHistories (
                        Id TEXT NOT NULL CONSTRAINT PK_AiEvaluationHistories PRIMARY KEY,
                        StudentId TEXT NOT NULL,
                        OfferId TEXT NOT NULL,
                        Provider TEXT NOT NULL,
                        PromptVersion TEXT NOT NULL,
                        CvFingerprint TEXT NOT NULL,
                        KeyVersion INTEGER NOT NULL,
                        MatchedSkillsNormalized TEXT NOT NULL,
                        MissingSkillsNormalized TEXT NOT NULL,
                        EvaluatedAtUtc TEXT NOT NULL,
                        ExpiresAtUtc TEXT NOT NULL,
                        ConsentVersion TEXT NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS IX_AiEvaluationHistories_StudentId_EvaluatedAtUtc
                        ON AiEvaluationHistories (StudentId, EvaluatedAtUtc);
                    CREATE INDEX IF NOT EXISTS IX_AiEvaluationHistories_ExpiresAtUtc
                        ON AiEvaluationHistories (ExpiresAtUtc);
                    """;
                command.ExecuteNonQuery();
            }
        }
        finally
        {
            if (shouldClose)
            {
                connection.Close();
            }
        }
    }

    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("InternHub")
            ?? "Data Source=internhub.db";

        services.AddDbContext<InternHubDbContext>(options =>
            options.UseSqlite(connectionString));
        services.AddScoped<IUnitOfWork>(serviceProvider =>
            serviceProvider.GetRequiredService<InternHubDbContext>());

        services.AddScoped<IStudentRepository, EfCoreStudentRepository>();
        services.AddScoped<IOfferRepository, EfCoreOfferRepository>();
        services.AddScoped<IInternshipCandidacyRepository, EfCoreInternshipCandidacyRepository>();
        services.AddScoped<IAtomicCandidacySubmission, EfCoreAtomicCandidacySubmission>();
        services.AddScoped<IAtomicCandidacyDecision, EfCoreAtomicCandidacyDecision>();
        services.AddScoped<IAtomicCandidacyWithdrawal, EfCoreAtomicCandidacyWithdrawal>();
        services.AddScoped<INotificationOutboxReader, EfCoreNotificationOutboxReader>();
        services.AddScoped<IRecruiterCompanyAccessLookup, UnconfiguredRecruiterCompanyAccessLookup>();
        services.AddScoped<ISupportSessionLookup, EfCoreSupportSessionLookup>();
        services.AddScoped<IAiEvaluationHistoryRepository>(serviceProvider =>
            new EfCoreAiEvaluationHistoryRepository(
                serviceProvider.GetRequiredService<InternHubDbContext>(),
                serviceProvider.GetRequiredService<TimeProvider>()));
        services.AddSupportImpersonationEfCorePersistence<InternHubDbContext>();
        return services;
    }
}
