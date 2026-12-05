using FluentAssertions;
using InternHub.Api.Domain.Common;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Shared.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Integration.Persistence;

/// <summary>
/// The database is created by the application's migrations (InternHubSqliteFactory), not EnsureCreated.
/// </summary>
[Collection("Integration")]
public sealed class EfCoreRepositoryUnitOfWorkTests
{
    private static readonly DateTimeOffset NowUtc =
        new(2027, 5, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly DateTime OfferDeadlineUtc =
        new(2027, 6, 30, 23, 59, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Given_OfferAddedToRepository_When_UnitOfWorkSavesChanges_Then_OfferIsWrittenOnlyAfterSave()
    {
        // Arrange
        using var factory = new InternHubSqliteFactory(timeProvider: new FixedTimeProvider(NowUtc));
        var offer = new Offer("Backend intern", "Contoso", "C#, SQL", OfferDeadlineUtc, 2);
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Act
        repository.Add(offer);
        var existsBeforeSave = await OfferExistsInDatabaseAsync(factory, offer.Id);
        await unitOfWork.SaveChangesAsync();
        var existsAfterSave = await OfferExistsInDatabaseAsync(factory, offer.Id);

        // Assert
        existsBeforeSave.Should().BeFalse();
        existsAfterSave.Should().BeTrue();
    }

    private static async Task<bool> OfferExistsInDatabaseAsync(InternHubSqliteFactory factory, Guid offerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.Offers.AsNoTracking().AnyAsync(offer => offer.Id == offerId);
    }
}
