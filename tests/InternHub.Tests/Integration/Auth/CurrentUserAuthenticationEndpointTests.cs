using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using InternHub.Api.Domain.Auth;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.Auth.GetCurrentUser;
using InternHub.Api.Features.Offers.CreateOffer;
using InternHub.Domain.Students;
using InternHub.Tests.Integration.Infrastructure;
using InternHub.Tests.Shared.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static InternHub.Tests.Integration.Infrastructure.InternHubSqliteFactory;

namespace InternHub.Tests.Integration.Auth;

[Collection("Integration")]
public sealed class CurrentUserAuthenticationEndpointTests
{
    [Fact]
    public async Task Given_SimulatedStudent_When_RequestingCurrentUser_Then_ReturnsStudentNameAndAccountEmail()
    {
        // Arrange
        var student = new Student(Guid.NewGuid(), "Example Student", "student@example.test");
        var accountId = Guid.NewGuid();
        const string accountEmail = "account@example.test";
        using var factory = new InternHubSqliteFactory(identity: SimulatedIdentity.Student(student.Id, accountId));
        await factory.SeedAsync(db =>
        {
            db.Students.Add(student);
            db.Users.Add(new ApplicationUser { Id = accountId, StudentId = student.Id, Email = accountEmail });
        });
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/v1/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await response.Content.ReadFromJsonAsync<GetCurrentUserResponse>();
        profile.Should().Be(new GetCurrentUserResponse(accountId, "Student", student.Id, null,
            student.FullName, accountEmail));
    }

    [Fact]
    public async Task Given_RecruiterLoggedInThroughIdentity_When_RequestingCurrentUser_Then_ReturnsAccountProfile()
    {
        // Arrange
        using var factory = new InternHubSqliteFactory(authenticationMode: AuthenticationMode.RealBearer);
        var recruiterId = Guid.NewGuid();
        var account = await factory.CreateAccountAsync("Recruiter", recruiterId: recruiterId);
        using var client = await factory.LoginAsync(account.Email, account.Password);

        // Act
        using var response = await client.GetAsync("/api/v1/auth/me");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var profile = await response.Content.ReadFromJsonAsync<GetCurrentUserResponse>();
        profile.Should().Be(new GetCurrentUserResponse(account.AccountId, "Recruiter", null, recruiterId,
            null, account.Email));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Given_AccountStampChangedOrAccountDeleted_When_ReusingBearerToken_Then_ReturnsUnauthorized(
        bool deleteAccount)
    {
        // Arrange
        var now = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Utc);
        using var factory = new InternHubSqliteFactory(
            timeProvider: new FixedTimeProvider(now),
            authenticationMode: AuthenticationMode.RealBearer);
        var account = await factory.CreateAccountAsync("Recruiter", recruiterId: Guid.NewGuid());
        using var client = await factory.LoginAsync(account.Email, account.Password);
        using var originalResponse = await client.GetAsync("/api/v1/auth/me");
        originalResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(account.AccountId.ToString("D"));
            user.Should().NotBeNull();
            var change = deleteAccount
                ? await users.DeleteAsync(user!)
                : await users.UpdateSecurityStampAsync(user!);
            change.Succeeded.Should().BeTrue();
        }

        // Act
        using var profile = await client.GetAsync("/api/v1/auth/me");
        using var write = await client.PostAsJsonAsync("/api/v1/offers",
            new CreateOfferRequest("Internship", "Example Company", "C#", now.AddDays(1), 2));

        // Assert
        profile.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        write.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await factory.VerifyAsync<Offer, int>(offers => offers.CountAsync())).Should().Be(0);
    }
}
