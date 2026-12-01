using FluentAssertions;
using InternHub.Api.Features.AIHistory.GetMyHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;
using Xunit;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class GetMyHistoryHandlerTests
{
    [Fact]
    public async Task Given_AuthenticatedStudentWithHistory_When_GettingMyHistory_Then_ReturnsOnlySafeFields()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        var storedHistory = AiEvaluationHistoryTestSupport.CreateHistory(studentId);
        var anotherStudentsHistory = AiEvaluationHistoryTestSupport.CreateHistory(Guid.NewGuid());
        await repository.AddAsync(storedHistory);
        await repository.AddAsync(anotherStudentsHistory);
        var handler = new GetMyHistoryHandler(
            repository,
            new ClaimsPrincipalStudentAccessGuard());
        var query = new GetMyHistoryQuery(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId));

        // Act
        var result = await handler.HandleAsync(query);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().ContainSingle();
        result.Value![0].Id.Should().Be(storedHistory.Id);
        result.Value[0].OfferId.Should().Be(storedHistory.OfferId);
        result.Value[0].MatchedSkills.Should().Equal("csharp");
        result.Value[0].MissingSkills.Should().Equal("sql");
        repository.LastStudentId.Should().Be(studentId);
        typeof(GetMyHistoryResponse).GetProperties()
            .Select(property => property.Name)
            .Should()
            .NotContain(["CvFingerprint", "KeyVersion", "ConsentVersion"]);
    }

    [Fact]
    public async Task Given_UnauthenticatedUser_When_GettingMyHistory_Then_ReturnsUnauthorizedWithoutReading()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = new GetMyHistoryHandler(
            repository,
            new ClaimsPrincipalStudentAccessGuard());
        var query = new GetMyHistoryQuery(null);

        // Act
        var result = await handler.HandleAsync(query);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        repository.GetByStudentCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_Recruiter_When_GettingMyHistory_Then_ReturnsForbiddenWithoutReading()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = new GetMyHistoryHandler(
            repository,
            new ClaimsPrincipalStudentAccessGuard());
        var query = new GetMyHistoryQuery(
            AiEvaluationHistoryTestSupport.CreateRecruiterPrincipal());

        // Act
        var result = await handler.HandleAsync(query);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        repository.GetByStudentCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_StudentWithNoHistory_When_GettingMyHistory_Then_ReturnsEmptyCollection()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = new GetMyHistoryHandler(
            repository,
            new ClaimsPrincipalStudentAccessGuard());
        var query = new GetMyHistoryQuery(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId));

        // Act
        var result = await handler.HandleAsync(query);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        result.Value.Should().BeEmpty();
        repository.LastStudentId.Should().Be(studentId);
    }
}
