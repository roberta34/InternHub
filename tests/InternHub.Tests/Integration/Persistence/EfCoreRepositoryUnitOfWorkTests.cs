using FluentAssertions;
using InternHub.Api.Domain.Common;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Integration.Persistence;

/// <summary>
/// GetByIdAsync, Add and Remove only track changes; nothing reaches the database until
/// IUnitOfWork.SaveChangesAsync. The database is created by the application's migrations.
/// </summary>
[Collection("Integration")]
public sealed class EfCoreRepositoryUnitOfWorkTests : IDisposable
{
    private static readonly DateTimeOffset NowUtc =
        new(2027, 5, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly DateTime OfferDeadlineUtc =
        new(2027, 6, 30, 23, 59, 0, DateTimeKind.Utc);

    private static readonly DateTime ApplicationDateUtc =
        new(2027, 4, 20, 10, 15, 0, DateTimeKind.Utc);

    private readonly InternHubSqliteFactory _factory =
        new(timeProvider: new FixedTimeProvider(NowUtc));

    [Fact]
    public async Task Given_NewOffer_When_AddedWithoutSaveChanges_Then_DatabaseHasNoOffer()
    {
        // Arrange
        var offer = CreateOffer();

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IOfferRepository>().Add(offer);
        }

        // Assert
        (await OfferExistsAsync(offer.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task Given_NewOffer_When_AddedAndUnitOfWorkSaves_Then_OfferIsPersisted()
    {
        // Arrange
        var offer = CreateOffer();

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IOfferRepository>().Add(offer);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        // Assert
        (await OfferExistsAsync(offer.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Given_PersistedOffer_When_GettingByIdAsync_Then_ReturnsTrackedOffer()
    {
        // Arrange
        var offer = CreateOffer();
        await SeedAsync(offer);
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();

        // Act
        var result = await repository.GetByIdAsync(offer.Id);

        // Assert
        result.Should().NotBeNull();
        result!.Title.Should().Be(offer.Title);
        result.Deadline.Should().Be(OfferDeadlineUtc);
        db.Entry(result).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task Given_MissingOfferId_When_GettingByIdAsync_Then_ReturnsNull()
    {
        // Arrange
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();

        // Act
        var result = await repository.GetByIdAsync(Guid.Parse("0f000000-0000-0000-0000-000000000001"));

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task Given_CanceledToken_When_GettingOfferByIdAsync_Then_ThrowsOperationCanceled()
    {
        // Arrange
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var act = () => repository.GetByIdAsync(Guid.NewGuid(), cancellation.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Given_PersistedOffer_When_RemovedWithoutSaveChanges_Then_OfferStillExists()
    {
        // Arrange
        var offer = CreateOffer();
        await SeedAsync(offer);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();
            var tracked = await repository.GetByIdAsync(offer.Id);
            repository.Remove(tracked!);
        }

        // Assert
        (await OfferExistsAsync(offer.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Given_PersistedOffer_When_RemovedAndUnitOfWorkSaves_Then_OfferIsDeleted()
    {
        // Arrange
        var offer = CreateOffer();
        await SeedAsync(offer);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IOfferRepository>();
            var tracked = await repository.GetByIdAsync(offer.Id);
            repository.Remove(tracked!);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        // Assert
        (await OfferExistsAsync(offer.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task Given_NewStudent_When_AddedWithoutSaveChanges_Then_DatabaseHasNoStudent()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IStudentRepository>().Add(student);
        }

        // Assert
        (await StudentExistsAsync(student.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task Given_NewStudent_When_AddedAndUnitOfWorkSaves_Then_StudentIsPersisted()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IStudentRepository>().Add(student);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        // Assert
        (await StudentExistsAsync(student.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Given_PersistedStudent_When_GettingByIdAsync_Then_ReturnsStudent()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        await SeedAsync(student);
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IStudentRepository>();

        // Act
        var result = await repository.GetByIdAsync(student.Id);

        // Assert
        result.Should().NotBeNull();
        result!.Email.Should().Be("ana.pop@example.test");
        result.FullName.Should().Be(student.FullName);
    }

    [Fact]
    public async Task Given_MissingStudentId_When_GettingByIdAsync_Then_ReturnsNull()
    {
        // Arrange
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IStudentRepository>();

        // Act
        var result = await repository.GetByIdAsync(Guid.Parse("05000000-0000-0000-0000-000000000001"));

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task Given_PersistedStudent_When_RemovedWithoutSaveChanges_Then_StudentStillExists()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        await SeedAsync(student);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IStudentRepository>();
            var tracked = await repository.GetByIdAsync(student.Id);
            repository.Remove(tracked!);
        }

        // Assert
        (await StudentExistsAsync(student.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Given_PersistedStudent_When_RemovedAndUnitOfWorkSaves_Then_StudentIsDeleted()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        await SeedAsync(student);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IStudentRepository>();
            var tracked = await repository.GetByIdAsync(student.Id);
            repository.Remove(tracked!);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        // Assert
        (await StudentExistsAsync(student.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task Given_NewCandidacy_When_AddedWithoutSaveChanges_Then_DatabaseHasNoCandidacy()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        await SeedAsync(student, offer);
        var candidacy = CreateCandidacy(student.Id, offer.Id);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IInternshipCandidacyRepository>().Add(candidacy);
        }

        // Assert
        (await CandidacyExistsAsync(candidacy.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task Given_NewCandidacy_When_AddedAndUnitOfWorkSaves_Then_CandidacyIsPersisted()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        await SeedAsync(student, offer);
        var candidacy = CreateCandidacy(student.Id, offer.Id);

        // Act
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IInternshipCandidacyRepository>().Add(candidacy);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        }

        // Assert
        (await CandidacyExistsAsync(candidacy.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Given_PersistedCandidacy_When_GettingByIdAsync_Then_ReturnsCandidacy()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        var candidacy = CreateCandidacy(student.Id, offer.Id);
        await SeedAsync(student, offer, candidacy);
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IInternshipCandidacyRepository>();

        // Act
        var result = await repository.GetByIdAsync(candidacy.Id);

        // Assert
        result.Should().NotBeNull();
        result!.StudentId.Should().Be(student.Id);
        result.OfferId.Should().Be(offer.Id);
        result.Status.Should().Be(InternshipCandidacyStatus.Submitted);
        result.ApplicationDate.Should().Be(ApplicationDateUtc);
    }

    [Fact]
    public async Task Given_MissingCandidacyId_When_GettingByIdAsync_Then_ReturnsNull()
    {
        // Arrange
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IInternshipCandidacyRepository>();

        // Act
        var result = await repository.GetByIdAsync(Guid.Parse("0c000000-0000-0000-0000-000000000001"));

        // Assert
        result.Should().BeNull();
    }

    public void Dispose() => _factory.Dispose();

    private static Offer CreateOffer() =>
        new("Backend intern", "Contoso", "C#, SQL", OfferDeadlineUtc, 2);

    private static Student CreateStudent(string email) =>
        new(Guid.NewGuid(), "Ana Pop", email);

    private static InternshipCandidacy CreateCandidacy(Guid studentId, Guid offerId) =>
        new(Guid.NewGuid(), studentId, offerId, ApplicationDateUtc, InternshipCandidacyStatus.Submitted);

    private async Task SeedAsync(params object[] entities)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    private async Task<bool> OfferExistsAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.Offers.AsNoTracking().AnyAsync(offer => offer.Id == id);
    }

    private async Task<bool> StudentExistsAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.Students.AsNoTracking().AnyAsync(student => student.Id == id);
    }

    private async Task<bool> CandidacyExistsAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        return await db.InternshipCandidacies.AsNoTracking().AnyAsync(candidacy => candidacy.Id == id);
    }
}
