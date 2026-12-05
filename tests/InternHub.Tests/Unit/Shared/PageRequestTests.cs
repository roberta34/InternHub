using FluentAssertions;
using InternHub.Api.Features.Shared;

namespace InternHub.Tests.Unit.Shared;

public sealed class PageRequestTests
{
    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    [InlineData(1, 101)]
    public void Given_InvalidPageOrPageSize_When_Creating_Then_ReturnsValidationError(
        int page,
        int pageSize)
    {
        // Arrange & Act
        var result = PageRequest.Create(page, pageSize);

        // Assert
        result.Status.Should().Be(ResultStatus.Validation);
        result.Value.Should().BeNull();
        result.Error.Should().NotBeNullOrWhiteSpace();
    }
}
