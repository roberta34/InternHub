using FluentAssertions;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Tests.Integration.Persistence;

public sealed class UtcDateTimeConversionTests : IDisposable
{
    private static readonly DateTime FixedDeadlineUtc =
        new(2027, 3, 15, 14, 30, 45, DateTimeKind.Utc);

    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public UtcDateTimeConversionTests()
    {
        _connection.Open();
        using var db = CreateContext();
        db.Database.Migrate();
    }

    [Fact]
    public async Task Given_OfferWithUtcDeadline_When_SavedAndReadInNewContext_Then_DeadlineHasUtcKindAndSameValue()
    {
        // Arrange
        var offer = new Offer("Backend intern", "Contoso", "C#", FixedDeadlineUtc, 2);
        await using (var writeContext = CreateContext())
        {
            writeContext.Offers.Add(offer);
            await writeContext.SaveChangesAsync();
        }

        // Act
        await using var readContext = CreateContext();
        var storedDeadline = await readContext.Offers
            .AsNoTracking()
            .Where(storedOffer => storedOffer.Id == offer.Id)
            .Select(storedOffer => storedOffer.Deadline)
            .SingleAsync();

        // Assert
        storedDeadline.Kind.Should().Be(DateTimeKind.Utc);
        storedDeadline.Should().Be(FixedDeadlineUtc);
    }

    [Fact]
    public void Given_InternHubModel_When_ReadingDateTimeValuesFromProvider_Then_EveryDateTimeAndNullableDateTimePropertyReturnsUtc()
    {
        // Arrange
        using var db = CreateContext();
        var unspecifiedProviderValue = new DateTime(2027, 3, 15, 14, 30, 45, DateTimeKind.Unspecified);
        var dateTimeProperties = db.Model.GetEntityTypes()
            .SelectMany(entityType => entityType.GetProperties())
            .Where(property => property.ClrType == typeof(DateTime) || property.ClrType == typeof(DateTime?))
            .ToArray();

        // Act
        var kindsReadFromProvider = dateTimeProperties
            .Select(property => property.GetValueConverter()?.ConvertFromProvider(unspecifiedProviderValue))
            .Select(value => (value as DateTime?)?.Kind)
            .ToArray();

        // Assert
        dateTimeProperties.Should().Contain(property => property.ClrType == typeof(DateTime?));
        kindsReadFromProvider.Should().OnlyContain(kind => kind == DateTimeKind.Utc);
    }

    public void Dispose() => _connection.Dispose();

    private InternHubDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<InternHubDbContext>()
            .UseSqlite(_connection)
            .Options);
}
