using FluentAssertions;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Shared.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Integration.Persistence;

[Collection("Integration")]
public sealed class DemoDataSeedingTests
{
    [Fact]
    public async Task Given_SeededDemoDatabase_When_StartingAgain_Then_PreservesExistingRowsAndCredentials()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("internhub-demo-test-");
        var databasePath = Path.Combine(directory.FullName, "demo.db");
        var now = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        var settings = new Dictionary<string, string?>
        {
            ["Seed:DemoData"] = "true",
            ["Seed:DemoPasswords:Student"] = $"Test#{Guid.NewGuid():N}9",
            ["Seed:DemoPasswords:Recruiter"] = $"Test#{Guid.NewGuid():N}9",
            ["Seed:DemoPasswords:Admin"] = $"Test#{Guid.NewGuid():N}9",
            ["Seed:Recruiter:Email"] = null,
            ["Seed:Admin:Email"] = null
        };

        try
        {
            var before = await StartAndReadAsync(databasePath, now, settings);

            // Act
            var after = await StartAndReadAsync(databasePath, now.AddDays(1), settings);

            // Assert
            before.Accounts.Should().HaveCount(15);
            before.Students.Should().HaveCount(12);
            before.Offers.Should().HaveCount(12);
            before.Candidacies.Should().HaveCount(DemoSeedIds.Candidacies.Count);
            after.Accounts.SequenceEqual(before.Accounts).Should().BeTrue();
            after.Students.Should().Equal(before.Students);
            after.Offers.Should().Equal(before.Offers);
            after.Candidacies.Should().Equal(before.Candidacies);
        }
        finally
        {
            File.Delete(databasePath);
            directory.Delete();
        }
    }

    private static async Task<DemoSnapshot> StartAndReadAsync(
        string databasePath, DateTime now, Dictionary<string, string?> settings)
    {
        using var factory = new InternHubSqliteFactory(
            timeProvider: new FixedTimeProvider(now),
            sqliteConnectionString: $"Data Source={databasePath};Pooling=False");
        using var host = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")
            .ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings)));
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        var accounts = await db.Users.AsNoTracking().OrderBy(user => user.Id)
            .Select(user => new AccountSnapshot(user.Id, user.PasswordHash, user.SecurityStamp)).ToArrayAsync();
        var students = await db.Students.AsNoTracking().OrderBy(student => student.Id)
            .Select(student => student.Id).ToArrayAsync();
        var offers = await db.Offers.AsNoTracking().OrderBy(offer => offer.Id)
            .Select(offer => new OfferSnapshot(offer.Id, offer.Deadline)).ToArrayAsync();
        var candidacies = await db.InternshipCandidacies.AsNoTracking().OrderBy(item => item.Id)
            .Select(item => item.Id).ToArrayAsync();
        return new DemoSnapshot(accounts, students, offers, candidacies);
    }

    private sealed record AccountSnapshot(Guid Id, string? PasswordHash, string? SecurityStamp);
    private sealed record OfferSnapshot(Guid Id, DateTime Deadline);
    private sealed record DemoSnapshot(AccountSnapshot[] Accounts, Guid[] Students, OfferSnapshot[] Offers, Guid[] Candidacies);
}
