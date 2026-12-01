using FluentAssertions;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Infrastructure.Identity.Impersonation;

namespace InternHub.Tests.Unit.Impersonation;

public sealed class AllowlistImpersonationOperationAuthorizerTests
{
    private readonly AllowlistImpersonationOperationAuthorizer _authorizer = new();

    [Theory]
    [InlineData(SupportImpersonationOperation.ViewStudentProfile)]
    [InlineData(SupportImpersonationOperation.ViewStudentCandidacies)]
    [InlineData(SupportImpersonationOperation.ViewStudentCandidacySummary)]
    public void Given_AllowlistedReadOperationWithGetMethod_When_Authorizing_Then_AllowsOperation(
        SupportImpersonationOperation operation)
    {
        // Arrange
        const string httpMethod = "GET";

        // Act
        var decision = _authorizer.Authorize(operation, httpMethod);

        // Assert
        decision.IsAllowed.Should().BeTrue();
    }

    [Theory]
    [InlineData(SupportImpersonationOperation.UpdateOffer)]
    [InlineData(SupportImpersonationOperation.DecideCandidacy)]
    [InlineData(SupportImpersonationOperation.UpdateStudent)]
    [InlineData(SupportImpersonationOperation.DeleteStudent)]
    [InlineData(SupportImpersonationOperation.CreateCandidacy)]
    [InlineData(SupportImpersonationOperation.WithdrawCandidacy)]
    [InlineData(SupportImpersonationOperation.ChangeRolesOrPermissions)]
    [InlineData(SupportImpersonationOperation.PasswordOperation)]
    [InlineData(SupportImpersonationOperation.AiOperation)]
    public void Given_NonAllowlistedOperation_When_Authorizing_Then_DeniesEvenWithGetMethod(
        SupportImpersonationOperation operation)
    {
        // Arrange
        const string httpMethod = "GET";

        // Act
        var decision = _authorizer.Authorize(operation, httpMethod);

        // Assert
        decision.IsAllowed.Should().BeFalse();
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public void Given_AllowlistedOperationWithWriteHttpMethod_When_Authorizing_Then_DeniesOperation(
        string httpMethod)
    {
        // Arrange
        const SupportImpersonationOperation operation = SupportImpersonationOperation.ViewStudentProfile;

        // Act
        var decision = _authorizer.Authorize(operation, httpMethod);

        // Assert
        decision.IsAllowed.Should().BeFalse();
    }
}
