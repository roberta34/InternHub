# InternHub: .NET 10 to .NET 11

This note records only differences relevant to this repository. It does not
claim that every .NET 11 feature is used by InternHub.

## What changed in InternHub

| Area | .NET 10 baseline | .NET 11 target |
|---|---|---|
| Target framework | API and tests targeted `net10.0` | Both target `net11.0` |
| SDK / runtime | SDK `10.0.401`, runtime `10.0.12` in the validation environment | SDK `11.0.100`, runtime `11.0.0` installed and used for validation |
| EF Core / Identity | EF Core SQLite and Identity EF packages `10.0.14` | `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, and EF Design `11.0.0` |
| HTTP integration tests | `Microsoft.AspNetCore.Mvc.Testing` `10.0.13` | `Microsoft.AspNetCore.Mvc.Testing` `11.0.0` |
| Test SDK | `Microsoft.NET.Test.Sdk` `17.14.1` | `Microsoft.NET.Test.Sdk` `18.12.0` |
| Database startup | `EnsureCreated()` plus additive SQLite repairs | EF Core `Initial` migration plus a guarded baseline for matching populated databases |

These are stable, non-preview package versions. The API's Web SDK supplies the
ASP.NET Core shared framework; there is no separate explicit ASP.NET Core
runtime package reference. CI installs the `11.0.x` SDK channel. A
`global.json` pin was not added, so local SDK selection is not restricted to
one patch.

## Runtime and language compatibility

.NET 11 is generally available. Microsoft documents that EF Core 11 requires
the .NET 11 SDK to build and the .NET 11 runtime to run; it does not run on
earlier .NET versions. Consequently, reverting only a target framework is not
enough: the EF Core and ASP.NET Core package major versions must also be
reverted.

The .NET 11 SDK defaults `net11.0` projects to C# 15. This project does not pin
`LangVersion`; the migration did not require adopting new C# 15 syntax. The
runtime release also updates minimum supported hardware requirements. The
production deployment CPU/OS matrix has not been independently checked against
those requirements.

## ASP.NET Core, HTTP, and tests

The API and test host now use the .NET 11 shared framework and matching
`Microsoft.AspNetCore.Mvc.Testing` package. The API routes, Identity bearer
authentication setup, JSON contracts, and `HttpClient` test patterns were not
changed for this upgrade. The full existing suite was run on both targets; no
endpoint changes were introduced.

`Program.cs` does not configure OpenAPI generation, so there is no generated
OpenAPI document in this application to compare. The ASP.NET Core 11 release
notes describe features such as Blazor additions that this API does not use.
No ASP.NET-specific new feature was adopted; minimal API behavior was checked
through the existing endpoint tests rather than changed for the upgrade.

## EF Core and SQLite

The EF Core SQLite, Identity EF Core, and design-time packages are all version
`11.0.0`. The generated `Initial` migration reflects the current model,
including the P3 `AiEvaluationHistories` table, `ExpiresAtUtc`, and its
`StudentId/EvaluatedAtUtc` and `ExpiresAtUtc` indexes. Fresh SQLite databases
are created by applying the migration. Existing databases are baseline-stamped
only after schema comparison; see [Database schema updates](DatabaseSchemaUpdates.md).

SQLite-specific migration limitation verified with EF Core 11.0.0: EF's SQLite
provider does not generate `--idempotent` migration scripts. Generate scripts
for an explicit known `from` and `to` migration, and test them on a copy. The
application applies pending migrations through `Database.Migrate()`.

No query or persistence behavior was intentionally changed. The SQLite schema
baseline, repeated initialization, data preservation, and backup-restore
rollback are covered by real-SQLite integration tests. EF Core 11 query
translation or performance differences beyond those tests have not been
independently benchmarked for InternHub.

## Verification snapshot

The actual `.NET 10` pre-change run was **1,337 passed, 0 failed, 2 skipped**;
the skip cases are opt-in manual provider evaluations. After the framework
upgrade and migration tests, the full `.NET 11` run was **1,339 passed,
0 failed, 2 skipped**. Tests use synthetic data and local SQLite; Ollama is not
required.

Sources:

- [.NET 11 overview and GA status](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/overview)
- [C# 15 and default language version for `net11.0`](https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/csharp-15)
- [EF Core 11 What's New](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-11.0/whatsnew)
- [What's new in ASP.NET Core in .NET 11](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-11?view=aspnetcore-11.0)
- [EF Core SQLite 11.0.0](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/11.0.0)
- [ASP.NET Core Identity EF Core 11.0.0](https://www.nuget.org/packages/Microsoft.AspNetCore.Identity.EntityFrameworkCore/11.0.0)
- [ASP.NET Core MVC Testing 11.0.0](https://www.nuget.org/packages/Microsoft.AspNetCore.Mvc.Testing/11.0.0)

## Rollback to .NET 10

For a framework-only rollback before applying the EF migration, revert these
items together:

1. Change both project target frameworks to `net10.0`.
2. Set `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and
   `Microsoft.EntityFrameworkCore.Sqlite` to `10.0.14`; remove the
   `Microsoft.EntityFrameworkCore.Design` 11.0.0 reference or change it to a
   matching 10.0.14 reference if migrations tooling is still needed.
3. Set `Microsoft.AspNetCore.Mvc.Testing` to `10.0.13` and
   `Microsoft.NET.Test.Sdk` to `17.14.1`.
4. Change the CI setup-dotnet version from `11.0.x` to `10.0.x`.
5. From the repository root, run:

   ```text
   dotnet restore InternHub.slnx
   dotnet build InternHub.slnx
   dotnet test InternHub.slnx
   ```

If the database has already been migrated or baseline-stamped, stop the API and
restore the pre-upgrade SQLite backup before deploying the old application.
Follow the [database rollback procedure](DatabaseSchemaUpdates.md#general-rollback);
do not use the initial migration's `Down` operation on data that must be kept.
