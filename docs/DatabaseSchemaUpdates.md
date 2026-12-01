# Database schema updates

## EF Core migration baseline

The API now uses EF Core migrations through `MigrateAndBaseline`. The
`Initial` migration is generated from the current `InternHubDbContext` model and
includes the application tables, ASP.NET Core Identity tables, notification
outbox, and `AiEvaluationHistories` with its two indexes. Fresh databases are
created by applying this migration.

For a populated database without `__EFMigrationsHistory`, startup first runs
the existing additive `EnsureExistingSqliteSchema` repairs. It then compares
the SQLite tables, columns, primary keys, indexes, index filters, and foreign
keys with the current EF model. Only an exact match is marked as already at the
`Initial` baseline; the application records the migration ID and EF product
version in `__EFMigrationsHistory`, then applies any later pending migrations.
It does not drop or recreate existing tables. A mismatch stops startup with the
missing/different schema elements; resolve those explicitly and retain the
backup rather than bypassing the check.

Production startup no longer calls `EnsureCreated()`. It remains appropriate
for isolated tests that create disposable SQLite databases, but it does not
track migration history and must not be used to prepare a production database.

`EnsureExistingSqliteSchema` remains as a compatibility repair during this
transition. It adds `Offers.RecruiterId` when missing and creates the
notification outbox and AI history tables/indexes with `IF NOT EXISTS`. The AI
history schema includes `ExpiresAtUtc`, `IX_AiEvaluationHistories_StudentId_EvaluatedAtUtc`,
and `IX_AiEvaluationHistories_ExpiresAtUtc`. It does not repair an existing
partial/incompatible table, create Identity tables, or create the active
candidacy unique index.

### Populated database procedure

Use the following sequence for each database, including demo databases. Do not
run the updated API against a populated database before completing the backup
and preflight.

1. **Stop the API** and make a SQLite-consistent backup. From a shell with the
   `sqlite3` command-line tool:

   ```text
   sqlite3 .\internhub.db ".backup .\internhub.db.pre-initial.bak"
   ```

   Keep the backup outside any cleanup or deployment directory. Do not copy a
   live database file while the API is writing to it.

2. **Detect the database state.** Inspect the tables and any recorded
   migrations:

   ```sql
   SELECT type, name, tbl_name
   FROM sqlite_master
   WHERE type IN ('table', 'index')
   ORDER BY type, name;

   SELECT COUNT(*) AS HasMigrationHistory
   FROM sqlite_master
   WHERE type = 'table' AND name = '__EFMigrationsHistory';
   ```

   If `__EFMigrationsHistory` exists, inspect its rows before proceeding:

   ```sql
   SELECT MigrationId, ProductVersion
   FROM __EFMigrationsHistory
   ORDER BY MigrationId;
   ```

   A database already containing `20261201141340_Initial` is at the baseline;
   startup applies only migrations after it. Do not stamp a database that has
   an unexplained migration history or an incompatible schema.

3. **Repair legacy-only schema gaps before baseline.**

   - Run the active-candidacy duplicate check below. If duplicates exist, stop
     and resolve them using an approved retention decision. Do not remove rows
     automatically.
   - If Identity tables/indexes are absent, apply the additive Identity SQL
     below. `IF NOT EXISTS` does not fix a partial or incompatible Identity
     table; compare those definitions with the `Initial` migration first.
   - The API's compatibility initializer adds `Offers.RecruiterId`, the
     outbox, and AI history schema before checking the baseline. Do not
     hand-edit those tables to force a match.

4. **Baseline and migrate.** Start the updated API once. For a populated
   database without migration history, startup marks `Initial` as applied only
   after the complete schema check succeeds, then runs `Database.Migrate()`.
   A schema mismatch is an explicit startup error; do not delete the database
   or manually insert a migration-history row to suppress it. For a fresh
   database, startup applies `Initial` normally.

5. **Verify data and schema** using the queries below. Confirm the row counts
   against the pre-upgrade backup and verify the critical tables and indexes.
   Keep the backup until application and business-level checks are complete.

6. **Rollback on failure** by stopping the API and restoring the pre-migration
   backup as described in the rollback section. Do not use
   `dotnet ef database update 0` against a populated database: the `Initial`
   migration's `Down` operation drops its tables.

### Creating future migrations

Install the EF CLI matching the EF Core major version, then create and review a
migration and its snapshot:

```text
dotnet tool install --global dotnet-ef --version 11.0.0
dotnet ef migrations add <MigrationName> --project src/InternHub.Api/InternHub.Api.csproj --startup-project src/InternHub.Api/InternHub.Api.csproj --output-dir Infrastructure/Persistence/Migrations
```

For review or a known starting point, generate a normal (non-idempotent) SQL
script with explicit `from` and `to` migration IDs:

```text
dotnet ef migrations script 20261201141340_Initial <MigrationName> --project src/InternHub.Api/InternHub.Api.csproj --startup-project src/InternHub.Api/InternHub.Api.csproj --output migration.sql
```

EF Core's SQLite provider does not support `--idempotent` migration scripts.
Test a generated script against a disposable copy with a known migration state.
The application startup applies pending migrations through
`Database.Migrate()`; SQLite migrations do not replace the required backup and
preflight steps for production data.

### Legacy active-candidacy index

`EnsureCreated()` creates the current model only for a new database; it does
not add later indexes or columns to an existing database. The active-candidacy
uniqueness index must therefore be present before a legacy database can pass
the baseline validation.

The duplicate check must return no rows:

```sql
SELECT StudentId, OfferId, COUNT(*) AS ActiveCount
FROM InternshipCandidacies
WHERE Status IN ('Submitted', 'Shortlisted', 'Accepted', 'Waitlisted')
GROUP BY StudentId, OfferId
HAVING COUNT(*) > 1;
```

The query must return no rows before creating the index. Resolve any reported
duplicates using an approved data-retention decision; do not delete or recreate
the database automatically. After the duplicate check succeeds, apply:

```sql
CREATE UNIQUE INDEX IF NOT EXISTS IX_InternshipCandidacies_StudentId_OfferId
ON InternshipCandidacies (StudentId, OfferId)
WHERE Status IN ('Submitted', 'Shortlisted', 'Accepted', 'Waitlisted');
```

Back up the database first and verify the index afterward with:

```sql
SELECT name, sql
FROM sqlite_master
WHERE type = 'index'
  AND name = 'IX_InternshipCandidacies_StudentId_OfferId';
```

This index protects the one-active-candidacy rule for each student/offer pair. It
does not resolve the separate maximum-five-active-candidacies concurrency issue.

## Identity tables for existing databases

`EnsureCreated()` does not add the Identity schema to an existing database. The
following additive SQLite script was generated from the current EF Core model
and uses `IF NOT EXISTS`; it creates only the `AspNet*` tables and their indexes.
It does not replace existing application tables.

Before applying:

1. Stop the API and make a backup copy of `internhub.db`.
2. Verify the current Identity tables and indexes. If any are already present,
   compare their definitions with the script below; `IF NOT EXISTS` does not
   update an incompatible or partial schema.
3. Apply the script to the working/production database copy, never to the saved
   backup, then verify the resulting tables and indexes.

Inspect the existing schema:

```sql
SELECT type, name, tbl_name, sql
FROM sqlite_master
WHERE (type = 'table' AND name LIKE 'AspNet%')
   OR (type = 'index' AND tbl_name LIKE 'AspNet%')
ORDER BY type, name;
```

Apply this script only after the inspection:

```sql
CREATE TABLE IF NOT EXISTS "AspNetRoles" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_AspNetRoles" PRIMARY KEY,
    "Name" TEXT NULL,
    "NormalizedName" TEXT NULL,
    "ConcurrencyStamp" TEXT NULL
);

CREATE TABLE IF NOT EXISTS "AspNetUsers" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_AspNetUsers" PRIMARY KEY,
    "StudentId" TEXT NULL,
    "RecruiterId" TEXT NULL,
    "UserName" TEXT NULL,
    "NormalizedUserName" TEXT NULL,
    "Email" TEXT NULL,
    "NormalizedEmail" TEXT NULL,
    "EmailConfirmed" INTEGER NOT NULL,
    "PasswordHash" TEXT NULL,
    "SecurityStamp" TEXT NULL,
    "ConcurrencyStamp" TEXT NULL,
    "PhoneNumber" TEXT NULL,
    "PhoneNumberConfirmed" INTEGER NOT NULL,
    "TwoFactorEnabled" INTEGER NOT NULL,
    "LockoutEnd" TEXT NULL,
    "LockoutEnabled" INTEGER NOT NULL,
    "AccessFailedCount" INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS "AspNetRoleClaims" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AspNetRoleClaims" PRIMARY KEY AUTOINCREMENT,
    "RoleId" TEXT NOT NULL,
    "ClaimType" TEXT NULL,
    "ClaimValue" TEXT NULL,
    CONSTRAINT "FK_AspNetRoleClaims_AspNetRoles_RoleId"
        FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "AspNetUserClaims" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AspNetUserClaims" PRIMARY KEY AUTOINCREMENT,
    "UserId" TEXT NOT NULL,
    "ClaimType" TEXT NULL,
    "ClaimValue" TEXT NULL,
    CONSTRAINT "FK_AspNetUserClaims_AspNetUsers_UserId"
        FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "AspNetUserLogins" (
    "LoginProvider" TEXT NOT NULL,
    "ProviderKey" TEXT NOT NULL,
    "ProviderDisplayName" TEXT NULL,
    "UserId" TEXT NOT NULL,
    CONSTRAINT "PK_AspNetUserLogins" PRIMARY KEY ("LoginProvider", "ProviderKey"),
    CONSTRAINT "FK_AspNetUserLogins_AspNetUsers_UserId"
        FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "AspNetUserRoles" (
    "UserId" TEXT NOT NULL,
    "RoleId" TEXT NOT NULL,
    CONSTRAINT "PK_AspNetUserRoles" PRIMARY KEY ("UserId", "RoleId"),
    CONSTRAINT "FK_AspNetUserRoles_AspNetRoles_RoleId"
        FOREIGN KEY ("RoleId") REFERENCES "AspNetRoles" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_AspNetUserRoles_AspNetUsers_UserId"
        FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "AspNetUserTokens" (
    "UserId" TEXT NOT NULL,
    "LoginProvider" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Value" TEXT NULL,
    CONSTRAINT "PK_AspNetUserTokens" PRIMARY KEY ("UserId", "LoginProvider", "Name"),
    CONSTRAINT "FK_AspNetUserTokens_AspNetUsers_UserId"
        FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "IX_AspNetRoleClaims_RoleId"
    ON "AspNetRoleClaims" ("RoleId");
CREATE UNIQUE INDEX IF NOT EXISTS "RoleNameIndex"
    ON "AspNetRoles" ("NormalizedName");
CREATE INDEX IF NOT EXISTS "IX_AspNetUserClaims_UserId"
    ON "AspNetUserClaims" ("UserId");
CREATE INDEX IF NOT EXISTS "IX_AspNetUserLogins_UserId"
    ON "AspNetUserLogins" ("UserId");
CREATE INDEX IF NOT EXISTS "IX_AspNetUserRoles_RoleId"
    ON "AspNetUserRoles" ("RoleId");
CREATE INDEX IF NOT EXISTS "EmailIndex"
    ON "AspNetUsers" ("NormalizedEmail");
CREATE UNIQUE INDEX IF NOT EXISTS "UserNameIndex"
    ON "AspNetUsers" ("NormalizedUserName");
```

Verify after applying:

```sql
SELECT type, name, tbl_name, sql
FROM sqlite_master
WHERE (type = 'table' AND name LIKE 'AspNet%')
   OR (type = 'index' AND tbl_name LIKE 'AspNet%')
ORDER BY type, name;
```

The script intentionally does not alter or remove existing user, student, offer,
or candidacy data.

## Post-migration verification

Compare these counts with the backup (include all Identity tables, including
empty tables, in the operational record):

```sql
SELECT 'Offers' AS TableName, COUNT(*) AS RowCount FROM Offers
UNION ALL SELECT 'Students', COUNT(*) FROM Students
UNION ALL SELECT 'InternshipCandidacies', COUNT(*) FROM InternshipCandidacies
UNION ALL SELECT 'AspNetUsers', COUNT(*) FROM AspNetUsers
UNION ALL SELECT 'AspNetRoles', COUNT(*) FROM AspNetRoles
UNION ALL SELECT 'AspNetUserClaims', COUNT(*) FROM AspNetUserClaims
UNION ALL SELECT 'AspNetUserLogins', COUNT(*) FROM AspNetUserLogins
UNION ALL SELECT 'AspNetUserRoles', COUNT(*) FROM AspNetUserRoles
UNION ALL SELECT 'AspNetUserTokens', COUNT(*) FROM AspNetUserTokens
UNION ALL SELECT 'AspNetRoleClaims', COUNT(*) FROM AspNetRoleClaims
UNION ALL SELECT 'NotificationOutboxEntries', COUNT(*) FROM NotificationOutboxEntries
UNION ALL SELECT 'AiEvaluationHistories', COUNT(*) FROM AiEvaluationHistories;
```

Verify migration history and required tables/indexes:

```sql
SELECT MigrationId, ProductVersion
FROM __EFMigrationsHistory
ORDER BY MigrationId;

SELECT type, name, tbl_name, sql
FROM sqlite_master
WHERE name IN (
    'Offers',
    'Students',
    'InternshipCandidacies',
    'AspNetUsers',
    'AspNetRoles',
    'NotificationOutboxEntries',
    'AiEvaluationHistories',
    'IX_InternshipCandidacies_StudentId_OfferId',
    'IX_NotificationOutboxEntries_CandidacyId_Kind',
    'IX_NotificationOutboxEntries_OfferId_OccurredAtUtc',
    'IX_AiEvaluationHistories_StudentId_EvaluatedAtUtc',
    'IX_AiEvaluationHistories_ExpiresAtUtc'
)
ORDER BY type, name;

PRAGMA foreign_key_check;
```

Expected: all required objects are returned, counts match the backup except for
intentionally added schema objects, and `PRAGMA foreign_key_check` returns no
rows.

## General rollback

SQLite schema rollback is a **backup restore**, not a reverse migration. Stop
the API and ensure no process has the database open. Remove only stale SQLite
sidecar files after shutdown, then restore the verified backup:

```powershell
Remove-Item -LiteralPath .\internhub.db-wal, .\internhub.db-shm -ErrorAction SilentlyContinue
Copy-Item -LiteralPath .\internhub.db.pre-initial.bak -Destination .\internhub.db -Force
```

Restart the previously deployed application version, then repeat the row-count,
table/index, and foreign-key verification. Keep the failed database copy and
logs for diagnosis; never overwrite the only backup.
