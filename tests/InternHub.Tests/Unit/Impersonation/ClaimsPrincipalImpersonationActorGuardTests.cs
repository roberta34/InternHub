using System.Security.Claims;
using FluentAssertions;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using InternHub.Tests.Unit.Impersonation.Fakes;

namespace InternHub.Tests.Unit.Impersonation;

public sealed class ClaimsPrincipalImpersonationActorGuardTests
{
    private readonly ClaimsPrincipalImpersonationActorGuard _guard = new();

    [Fact]
    public void Given_UnauthenticatedPrincipal_When_ResolvingAdmin_Then_ReturnsUnauthorized()
    {
        // Arrange
        var principal = ImpersonationPrincipalFactory.Anonymous();

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.Unauthorized);
        result.ActorId.Should().BeNull();
    }

    [Fact]
    public void Given_AuthenticatedStudent_When_ResolvingAdmin_Then_ReturnsForbidden()
    {
        // Arrange
        var principal = ImpersonationPrincipalFactory.Student(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.Forbidden);
        result.ActorId.Should().BeNull();
    }

    [Fact]
    public void Given_AuthenticatedRecruiter_When_ResolvingAdmin_Then_ReturnsForbidden()
    {
        // Arrange
        var principal = ImpersonationPrincipalFactory.Recruiter(Guid.NewGuid(), Guid.NewGuid());

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.Forbidden);
        result.ActorId.Should().BeNull();
    }

    [Fact]
    public void Given_AuthenticatedAdmin_When_ResolvingAdmin_Then_ReturnsAuthorizedActorIdWithoutMutatingPrincipal()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var principal = ImpersonationPrincipalFactory.Admin(adminId);
        var originalClaimCount = principal.Claims.Count();

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.Authorized);
        result.ActorId.Should().Be(adminId);
        principal.Claims.Count().Should().Be(originalClaimCount);
    }

    [Theory]
    [InlineData("impersonation_session_id")]
    [InlineData("impersonated_by")]
    [InlineData("is_impersonating")]
    [InlineData("act")]
    public void Given_AdminWithNestedImpersonationClaim_When_ResolvingAdmin_Then_ReturnsNestedImpersonation(
        string claimType)
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var principal = ImpersonationPrincipalFactory.Admin(adminId, new Claim(claimType, "active-session"));

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.NestedImpersonation);
        result.ActorId.Should().BeNull();
        result.ObservedCallerId.Should().Be(adminId);
    }

    [Fact]
    public void Given_AdminWithContradictoryStudentRole_When_ResolvingAdmin_Then_ReturnsForbidden()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var principal = ImpersonationPrincipalFactory.Admin(
            adminId,
            new Claim(ImpersonationSecurityConstants.RoleClaimType, ImpersonationSecurityConstants.StudentRole));

        // Act
        var result = _guard.ResolveAuthenticatedAdmin(principal);

        // Assert
        result.Status.Should().Be(ImpersonationActorStatus.Forbidden);
    }
}
