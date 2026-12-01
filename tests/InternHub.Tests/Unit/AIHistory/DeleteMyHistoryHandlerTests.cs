using FluentAssertions;
using InternHub.Api.Features.AIHistory.DeleteMyHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;

namespace InternHub.Tests.Unit.AIHistory;

public sealed class DeleteMyHistoryHandlerTests
{
    [Fact]
    public async Task Given_StudentWithHistory_When_DeletingMyHistory_Then_DeletesOwnedRecordsIdempotently()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        await repository.AddAsync(AiEvaluationHistoryTestSupport.CreateHistory(studentId));
        await repository.AddAsync(AiEvaluationHistoryTestSupport.CreateHistory(studentId));
        var handler = CreateHandler(repository);
        var command = new DeleteMyHistoryCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId));

        // Act
        var firstResult = await handler.HandleAsync(command);
        var secondResult = await handler.HandleAsync(command);

        // Assert
        firstResult.Status.Should().Be(ResultStatus.Success);
        secondResult.Status.Should().Be(ResultStatus.Success);
        repository.DeleteByStudentCalls.Should().Be(2);
        repository.LastDeletedStudentId.Should().Be(studentId);
        (await repository.GetByStudentAsync(studentId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Given_StudentWithoutHistory_When_DeletingMyHistory_Then_ReturnsSuccess()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = CreateHandler(repository);
        var command = new DeleteMyHistoryCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId));

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        repository.DeleteByStudentCalls.Should().Be(1);
        repository.LastDeletedStudentId.Should().Be(studentId);
    }

    [Fact]
    public async Task Given_UnauthenticatedUser_When_DeletingMyHistory_Then_ReturnsUnauthorizedWithoutDeleting()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = CreateHandler(repository);
        var command = new DeleteMyHistoryCommand(null);

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Unauthorized);
        repository.DeleteByStudentCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_Recruiter_When_DeletingMyHistory_Then_ReturnsForbiddenWithoutDeleting()
    {
        // Arrange
        var repository = new FakeAiEvaluationHistoryRepository();
        var handler = CreateHandler(repository);
        var command = new DeleteMyHistoryCommand(
            AiEvaluationHistoryTestSupport.CreateRecruiterPrincipal());

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Forbidden);
        repository.DeleteByStudentCalls.Should().Be(0);
    }

    [Fact]
    public async Task Given_HistoryForTwoStudents_When_DeletingMyHistory_Then_PreservesOtherStudentsRecords()
    {
        // Arrange
        var studentId = Guid.NewGuid();
        var otherStudentId = Guid.NewGuid();
        var repository = new FakeAiEvaluationHistoryRepository();
        await repository.AddAsync(AiEvaluationHistoryTestSupport.CreateHistory(studentId));
        await repository.AddAsync(AiEvaluationHistoryTestSupport.CreateHistory(otherStudentId));
        var handler = CreateHandler(repository);
        var command = new DeleteMyHistoryCommand(
            AiEvaluationHistoryTestSupport.CreateStudentPrincipal(studentId));

        // Act
        var result = await handler.HandleAsync(command);

        // Assert
        result.Status.Should().Be(ResultStatus.Success);
        repository.LastDeletedStudentId.Should().Be(studentId);
        (await repository.GetByStudentAsync(studentId)).Should().BeEmpty();
        (await repository.GetByStudentAsync(otherStudentId)).Should().ContainSingle()
            .Which.StudentId.Should().Be(otherStudentId);
    }

    private static DeleteMyHistoryHandler CreateHandler(
        FakeAiEvaluationHistoryRepository repository) =>
        new(repository, new ClaimsPrincipalStudentAccessGuard());
}
