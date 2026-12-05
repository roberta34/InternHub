using FluentAssertions;
using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Persistence;
using InternHub.Domain.Students;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Unit.AIInsights.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Integration.Persistence;

/// <summary>
/// The read-only queries added for the Sprint 7 commands, against a database created by the
/// application's migrations.
/// </summary>
[Collection("Integration")]
public sealed class EfCoreSprint7QueryTests : IDisposable
{
    private static readonly DateTimeOffset NowUtc =
        new(2027, 5, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly DateTime OfferDeadlineUtc =
        new(2027, 6, 30, 23, 59, 0, DateTimeKind.Utc);

    private static readonly DateTime ApplicationDateUtc =
        new(2027, 4, 20, 10, 15, 0, DateTimeKind.Utc);

    private readonly InternHubSqliteFactory _factory =
        new(timeProvider: new FixedTimeProvider(NowUtc));

    [Theory]
    [InlineData(InternshipCandidacyStatus.Submitted)]
    [InlineData(InternshipCandidacyStatus.Rejected)]
    [InlineData(InternshipCandidacyStatus.Withdrawn)]
    public async Task Given_StudentWithCandidacyInAnyStatus_When_CheckingExistsForStudent_Then_ReturnsTrue(
        InternshipCandidacyStatus status)
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        await SeedAsync(student, offer, CreateCandidacy(student.Id, offer.Id, status));

        // Act
        var exists = await WithCandidaciesAsync(repository => repository.ExistsForStudentAsync(student.Id));

        // Assert
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task Given_OnlyAnotherStudentHasCandidacies_When_CheckingExistsForStudent_Then_ReturnsFalse()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var otherStudent = CreateStudent("ion.ionescu@example.test");
        var offer = CreateOffer();
        await SeedAsync(student, otherStudent, offer, CreateCandidacy(otherStudent.Id, offer.Id));

        // Act
        var exists = await WithCandidaciesAsync(repository => repository.ExistsForStudentAsync(student.Id));

        // Assert
        exists.Should().BeFalse();
    }

    [Fact]
    public async Task Given_OfferWithCandidacy_When_CheckingExistsForOffer_Then_ReturnsTrue()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        await SeedAsync(student, offer, CreateCandidacy(student.Id, offer.Id, InternshipCandidacyStatus.Withdrawn));

        // Act
        var exists = await WithCandidaciesAsync(repository => repository.ExistsForOfferAsync(offer.Id));

        // Assert
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task Given_OnlyAnotherOfferHasCandidacies_When_CheckingExistsForOffer_Then_ReturnsFalse()
    {
        // Arrange
        var student = CreateStudent("ana.pop@example.test");
        var offer = CreateOffer();
        var otherOffer = CreateOffer();
        await SeedAsync(student, offer, otherOffer, CreateCandidacy(student.Id, otherOffer.Id));

        // Act
        var exists = await WithCandidaciesAsync(repository => repository.ExistsForOfferAsync(offer.Id));

        // Assert
        exists.Should().BeFalse();
    }

    [Fact]
    public async Task Given_CandidaciesInMixedStatuses_When_CountingAcceptedForOffer_Then_CountsOnlyAcceptedOnThatOffer()
    {
        // Arrange
        var students = Enumerable.Range(1, 5)
            .Select(index => CreateStudent($"student{index}@example.test"))
            .ToArray();
        var offer = CreateOffer();
        var otherOffer = CreateOffer();
        await SeedAsync([.. students, offer, otherOffer]);
        await SeedAsync(
            CreateCandidacy(students[0].Id, offer.Id, InternshipCandidacyStatus.Accepted),
            CreateCandidacy(students[1].Id, offer.Id, InternshipCandidacyStatus.Accepted),
            CreateCandidacy(students[2].Id, offer.Id, InternshipCandidacyStatus.Waitlisted),
            CreateCandidacy(students[3].Id, offer.Id, InternshipCandidacyStatus.Submitted),
            CreateCandidacy(students[4].Id, otherOffer.Id, InternshipCandidacyStatus.Accepted));

        // Act
        var accepted = await WithCandidaciesAsync(repository => repository.CountAcceptedForOfferAsync(offer.Id));

        // Assert
        accepted.Should().Be(2);
    }

    [Fact]
    public async Task Given_OfferWithoutCandidacies_When_CountingAcceptedForOffer_Then_ReturnsZero()
    {
        // Arrange
        var offer = CreateOffer();
        await SeedAsync(offer);

        // Act
        var accepted = await WithCandidaciesAsync(repository => repository.CountAcceptedForOfferAsync(offer.Id));

        // Assert
        accepted.Should().Be(0);
    }

    [Fact]
    public async Task Given_EmailOfAnotherStudent_When_CheckingEmailExists_Then_ReturnsTrue()
    {
        // Arrange
        var owner = CreateStudent("ana.pop@example.test");
        var other = CreateStudent("ion.ionescu@example.test");
        await SeedAsync(owner, other);

        // Act
        var exists = await WithStudentsAsync(repository =>
            repository.EmailExistsAsync("ana.pop@example.test", other.Id));

        // Assert
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task Given_EmailWithDifferentCaseAndSpaces_When_CheckingEmailExists_Then_MatchesStoredEmail()
    {
        // Arrange
        var owner = CreateStudent("ana.pop@example.test");
        await SeedAsync(owner);

        // Act
        var exists = await WithStudentsAsync(repository =>
            repository.EmailExistsAsync("  Ana.Pop@Example.TEST ", null));

        // Assert
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task Given_OwnEmailAndOwnerExcluded_When_CheckingEmailExists_Then_ReturnsFalse()
    {
        // Arrange
        var owner = CreateStudent("ana.pop@example.test");
        await SeedAsync(owner);

        // Act
        var exists = await WithStudentsAsync(repository =>
            repository.EmailExistsAsync("ana.pop@example.test", owner.Id));

        // Assert
        exists.Should().BeFalse();
    }

    [Fact]
    public async Task Given_UnusedEmail_When_CheckingEmailExists_Then_ReturnsFalse()
    {
        // Arrange
        await SeedAsync(CreateStudent("ana.pop@example.test"));

        // Act
        var exists = await WithStudentsAsync(repository =>
            repository.EmailExistsAsync("maria.stan@example.test", null));

        // Assert
        exists.Should().BeFalse();
    }

    [Fact]
    public async Task Given_ActiveUnexpiredSessionForStudent_When_CheckingActiveSession_Then_ReturnsTrue()
    {
        // Arrange
        var studentId = Guid.Parse("5a000000-0000-0000-0000-000000000001");
        await SeedAsync(CreateSession(
            studentId,
            createdAtUtc: NowUtc.UtcDateTime.AddMinutes(-10),
            expiresAtUtc: NowUtc.UtcDateTime.AddMinutes(5)));

        // Act
        var hasActive = await WithSupportSessionsAsync(lookup => lookup.HasActiveSessionForStudentAsync(studentId));

        // Assert
        hasActive.Should().BeTrue();
    }

    [Fact]
    public async Task Given_ActiveSessionPastExpiry_When_CheckingActiveSession_Then_ReturnsFalse()
    {
        // Arrange
        var studentId = Guid.Parse("5a000000-0000-0000-0000-000000000001");
        await SeedAsync(CreateSession(
            studentId,
            createdAtUtc: NowUtc.UtcDateTime.AddMinutes(-15),
            expiresAtUtc: NowUtc.UtcDateTime));

        // Act
        var hasActive = await WithSupportSessionsAsync(lookup => lookup.HasActiveSessionForStudentAsync(studentId));

        // Assert
        hasActive.Should().BeFalse();
    }

    [Fact]
    public async Task Given_StoppedSessionForStudent_When_CheckingActiveSession_Then_ReturnsFalse()
    {
        // Arrange
        var studentId = Guid.Parse("5a000000-0000-0000-0000-000000000001");
        var session = CreateSession(
            studentId,
            createdAtUtc: NowUtc.UtcDateTime.AddMinutes(-10),
            expiresAtUtc: NowUtc.UtcDateTime.AddMinutes(5));
        session.Stop(NowUtc.UtcDateTime.AddMinutes(-5)).Should().BeTrue();
        await SeedAsync(session);

        // Act
        var hasActive = await WithSupportSessionsAsync(lookup => lookup.HasActiveSessionForStudentAsync(studentId));

        // Assert
        hasActive.Should().BeFalse();
    }

    [Fact]
    public async Task Given_ActiveSessionForAnotherStudent_When_CheckingActiveSession_Then_ReturnsFalse()
    {
        // Arrange
        var studentId = Guid.Parse("5a000000-0000-0000-0000-000000000001");
        var otherStudentId = Guid.Parse("5a000000-0000-0000-0000-000000000002");
        await SeedAsync(CreateSession(
            otherStudentId,
            createdAtUtc: NowUtc.UtcDateTime.AddMinutes(-10),
            expiresAtUtc: NowUtc.UtcDateTime.AddMinutes(5)));

        // Act
        var hasActive = await WithSupportSessionsAsync(lookup => lookup.HasActiveSessionForStudentAsync(studentId));

        // Assert
        hasActive.Should().BeFalse();
    }

    public void Dispose() => _factory.Dispose();

    private static Offer CreateOffer() =>
        new("Backend intern", "Contoso", "C#, SQL", OfferDeadlineUtc, 2);

    private static Student CreateStudent(string email) =>
        new(Guid.NewGuid(), "Test Student", email);

    private static InternshipCandidacy CreateCandidacy(
        Guid studentId,
        Guid offerId,
        InternshipCandidacyStatus status = InternshipCandidacyStatus.Submitted) =>
        new(Guid.NewGuid(), studentId, offerId, ApplicationDateUtc, status);

    private static ImpersonationSession CreateSession(
        Guid subjectStudentId,
        DateTime createdAtUtc,
        DateTime expiresAtUtc) =>
        ImpersonationSession.Create(
            Guid.NewGuid(),
            $"opaque-session-{Guid.NewGuid():N}",
            actorId: Guid.NewGuid(),
            subjectId: Guid.NewGuid(),
            subjectStudentId,
            "Investigating ticket SUP-701",
            createdAtUtc,
            expiresAtUtc).Value!;

    private async Task SeedAsync(params object[] entities)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InternHubDbContext>();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    private Task<T> WithCandidaciesAsync<T>(Func<IInternshipCandidacyRepository, Task<T>> query) =>
        WithServiceAsync(query);

    private Task<T> WithStudentsAsync<T>(Func<IStudentRepository, Task<T>> query) =>
        WithServiceAsync(query);

    private Task<T> WithSupportSessionsAsync<T>(Func<ISupportSessionLookup, Task<T>> query) =>
        WithServiceAsync(query);

    private async Task<T> WithServiceAsync<TService, T>(Func<TService, Task<T>> query)
        where TService : notnull
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
