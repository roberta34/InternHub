using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InternHub.Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201182554_AddSupportImpersonation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ImpersonationAuditRecords",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                ActorId = table.Column<string>(type: "TEXT", nullable: false),
                SubjectId = table.Column<string>(type: "TEXT", nullable: false),
                ImpersonationSessionId = table.Column<string>(type: "TEXT", nullable: true),
                Action = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                Outcome = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImpersonationAuditRecords", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ImpersonationSessions",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                OpaqueSessionId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                ActorId = table.Column<string>(type: "TEXT", nullable: false),
                SubjectId = table.Column<string>(type: "TEXT", nullable: false),
                SubjectStudentId = table.Column<string>(type: "TEXT", nullable: true),
                Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                EndedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                RevocationReason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                Version = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ImpersonationSessions", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationAuditRecords_ActorId_OccurredAtUtc",
            table: "ImpersonationAuditRecords",
            columns: new[] { "ActorId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationAuditRecords_ImpersonationSessionId",
            table: "ImpersonationAuditRecords",
            column: "ImpersonationSessionId");

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationAuditRecords_OccurredAtUtc",
            table: "ImpersonationAuditRecords",
            column: "OccurredAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationAuditRecords_SubjectId_OccurredAtUtc",
            table: "ImpersonationAuditRecords",
            columns: new[] { "SubjectId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationSessions_ActorId_Active",
            table: "ImpersonationSessions",
            column: "ActorId",
            unique: true,
            filter: "[Status] = 'Active'");

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationSessions_ActorId_Status",
            table: "ImpersonationSessions",
            columns: new[] { "ActorId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationSessions_ExpiresAtUtc",
            table: "ImpersonationSessions",
            column: "ExpiresAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_ImpersonationSessions_OpaqueSessionId",
            table: "ImpersonationSessions",
            column: "OpaqueSessionId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ImpersonationAuditRecords");

        migrationBuilder.DropTable(
            name: "ImpersonationSessions");
    }
}
