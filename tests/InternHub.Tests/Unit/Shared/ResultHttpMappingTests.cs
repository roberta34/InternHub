using System.Text.Json;
using FluentAssertions;
using InternHub.Api.Features.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Tests.Unit.Shared;

public sealed class ResultHttpMappingTests
{
    private const string ErrorMessage = "Something went wrong.";

    public static TheoryData<ResultStatus> FailureStatuses() =>
        new(Enum.GetValues<ResultStatus>().Where(status => status != ResultStatus.Success));

    [Theory]
    [InlineData(ResultStatus.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(ResultStatus.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ResultStatus.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ResultStatus.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ResultStatus.Forbidden, StatusCodes.Status403Forbidden)]
    public async Task Given_FailureWithStringError_When_MappingFailure_Then_ReturnsStatusWithJsonStringBody(
        ResultStatus status,
        int expectedStatusCode)
    {
        // Arrange
        var result = CreateFailure(status);

        // Act
        var response = await ExecuteAsync(result.ToFailure());

        // Assert
        response.StatusCode.Should().Be(expectedStatusCode);
        response.ContentType.Should().StartWith("application/json");
        JsonSerializer.Deserialize<string>(response.Body).Should().Be(ErrorMessage);
    }

    [Fact]
    public async Task Given_ServiceUnavailableFailure_When_MappingFailure_Then_Returns503ProblemDetailsWithDetail()
    {
        // Arrange
        var result = Result<string>.ServiceUnavailable(ErrorMessage);

        // Act
        var response = await ExecuteAsync(result.ToFailure());
        using var problem = JsonDocument.Parse(response.Body);

        // Assert
        response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
        response.ContentType.Should().StartWith("application/problem+json");
        problem.RootElement.GetProperty("status").GetInt32()
            .Should().Be(StatusCodes.Status503ServiceUnavailable);
        problem.RootElement.GetProperty("detail").GetString().Should().Be(ErrorMessage);
    }

    [Fact]
    public void Given_SuccessResult_When_MappingFailure_Then_ThrowsInvalidOperationException()
    {
        // Arrange
        var result = Result<string>.Success("value");

        // Act
        var act = () => result.ToFailure();

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Success is not a failure.");
    }

    [Theory]
    [MemberData(nameof(FailureStatuses))]
    public void Given_AnyFailureStatus_When_MappingFailure_Then_StatusHasAMapping(ResultStatus status)
    {
        // Arrange
        var result = CreateFailure(status);

        // Act
        var act = () => result.ToFailure();

        // Assert
        act.Should().NotThrow();
    }

    private static Result<string> CreateFailure(ResultStatus status) =>
        new Dictionary<ResultStatus, Func<string, Result<string>>>
        {
            [ResultStatus.Validation] = Result<string>.Validation,
            [ResultStatus.NotFound] = Result<string>.NotFound,
            [ResultStatus.Conflict] = Result<string>.Conflict,
            [ResultStatus.Unauthorized] = Result<string>.Unauthorized,
            [ResultStatus.Forbidden] = Result<string>.Forbidden,
            [ResultStatus.ServiceUnavailable] = Result<string>.ServiceUnavailable
        }[status](ErrorMessage);

    private static async Task<(int StatusCode, string? ContentType, string Body)> ExecuteAsync(IResult httpResult)
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails()
            .BuildServiceProvider();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = body;

        await httpResult.ExecuteAsync(context);

        return (
            context.Response.StatusCode,
            context.Response.ContentType,
            System.Text.Encoding.UTF8.GetString(body.ToArray()));
    }
}
