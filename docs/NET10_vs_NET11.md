# .NET 10 to .NET 11 rollback

The framework upgrade changes both project target frameworks, the matching
ASP.NET Core/EF Core packages, and the CI SDK channel. To roll back the upgrade:

1. Revert `src/InternHub.Api/InternHub.Api.csproj` and
   `tests/InternHub.Tests/InternHub.Tests.csproj` to `net10.0`.
2. Restore the API package versions
   `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and
   `Microsoft.EntityFrameworkCore.Sqlite` to `10.0.14`.
3. Restore the test package versions `Microsoft.AspNetCore.Mvc.Testing` to
   `10.0.13` and `Microsoft.NET.Test.Sdk` to `17.14.1`.
4. Change `.github/workflows/ci.yml` setup back to `10.0.x`.
5. From the repository root, run `dotnet restore InternHub.slnx`,
   `dotnet build InternHub.slnx`, and `dotnet test InternHub.slnx`.

No database downgrade or data rewrite is required for this framework-only
rollback. If a later EF migration has already been applied, follow the database
rollback procedure in [Database schema updates](./DatabaseSchemaUpdates.md)
before rolling back application code.
