using System.Net;
using System.Text;
using FluentAssertions;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Tests;

public class HttpResponseReaderTests
{
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Created)]
    public async Task Given_JsonObjectSuccess_When_ReadingResponse_Then_ReturnsValue(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            statusCode,
            """{"id":7,"name":"Internship"}""");

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new ExampleResponse(7, "Internship"));
        result.Error.Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Created)]
    public async Task Given_JsonArrayWithoutTotal_When_ReadingUnpaginatedList_Then_ReturnsItems(
        HttpStatusCode statusCode)
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            statusCode,
            """[{"id":1,"name":"First"},{"id":2,"name":"Second"}]""");

        // Act
        var result = await reader.Value.ReadUnpaginatedListAsync<ExampleResponse>(response);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new ExampleResponse(1, "First"),
            new ExampleResponse(2, "Second"));
    }

    [Fact]
    public async Task Given_NoContentSuccess_When_ReadingNoContent_Then_ReturnsSuccess()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = new HttpResponseMessage(HttpStatusCode.NoContent);

        // Act
        var result = await reader.Value.ReadNoContentAsync(response);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(ApiNoContent.Value);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, ApiErrorType.Validation)]
    [InlineData(HttpStatusCode.Unauthorized, ApiErrorType.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, ApiErrorType.Forbidden)]
    [InlineData(HttpStatusCode.NotFound, ApiErrorType.NotFound)]
    [InlineData(HttpStatusCode.Conflict, ApiErrorType.Conflict)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ApiErrorType.ServiceUnavailable)]
    public async Task Given_KnownHttpError_When_ReadingResponse_Then_MapsErrorType(
        HttpStatusCode statusCode,
        ApiErrorType expectedType)
    {
        // Arrange
        using var reader = CreateReader();
        using var response = new HttpResponseMessage(statusCode)
        {
            Content = new ByteArrayContent([])
        };

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error!.Type.Should().Be(expectedType);
        result.Error.StatusCode.Should().Be(statusCode);
        result.Error.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Given_JsonStringError_When_ReadingResponse_Then_ReturnsLegacyMessage()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.BadRequest,
            "\"Page must be greater than or equal to 1.\"");

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Message.Should().Be("Page must be greater than or equal to 1.");
    }

    [Fact]
    public async Task Given_PlainTextError_When_ReadingResponse_Then_ReturnsSanitizedMessage()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("  Resource\r\nnot found.  ", Encoding.UTF8, "text/plain")
        };

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Message.Should().Be("Resource  not found.");
    }

    [Fact]
    public async Task Given_ProblemDetails_When_ReadingServiceUnavailable_Then_ReturnsDetail()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.ServiceUnavailable,
            """{"type":"about:blank","title":"Unavailable","status":503,"detail":"AI provider unavailable."}""",
            "application/problem+json");

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Type.Should().Be(ApiErrorType.ServiceUnavailable);
        result.Error.Message.Should().Be("AI provider unavailable.");
    }

    [Fact]
    public async Task Given_EmptyUnauthorizedBody_When_ReadingResponse_Then_ReturnsSafeDefault()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new ByteArrayContent([])
        };

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Message.Should().Be("Authentication is required.");
    }

    [Fact]
    public async Task Given_InvalidSuccessJson_When_ReadingResponse_Then_DoesNotExposePayload()
    {
        // Arrange
        const string invalidSensitivePayload = "{invalid password=do-not-expose";
        using var reader = CreateReader();
        using var response = JsonResponse(HttpStatusCode.OK, invalidSensitivePayload);

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Type.Should().Be(ApiErrorType.InvalidResponse);
        result.Error.Message.Should().Be("The API returned an invalid response.");
        result.Error.Message.Should().NotContain("password");
    }

    [Fact]
    public async Task Given_InvalidJsonError_When_ReadingResponse_Then_DoesNotExposePayload()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.Conflict,
            "{invalid token=do-not-expose");

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Error!.Message.Should().Be(
            "The request conflicts with the current resource state.");
        result.Error.Message.Should().NotContain("token");
    }

    [Fact]
    public async Task Given_AiHeaders_When_ReadingResponse_Then_ReturnsTypedMetadata()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """{"id":1,"name":"Feedback"}""");
        response.Headers.Add(ApiResponseHeaderReader.AiProvider, "Baseline");
        response.Headers.Add(ApiResponseHeaderReader.AiFallback, "false");
        response.Headers.Add(ApiResponseHeaderReader.AiHistory, "saved");

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Metadata.Should().Be(new ApiResponseMetadata("Baseline", false, "saved"));
    }

    [Fact]
    public async Task Given_InvalidAiHeaders_When_ReadingResponse_Then_IgnoresUnsafeMetadata()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """{"id":1,"name":"Feedback"}""");
        response.Headers.TryAddWithoutValidation(ApiResponseHeaderReader.AiFallback, "not-a-boolean");
        response.Headers.TryAddWithoutValidation(ApiResponseHeaderReader.AiHistory, "unknown");
        response.Headers.TryAddWithoutValidation(
            ApiResponseHeaderReader.AiProvider,
            new string('A', 65));

        // Act
        var result = await reader.Value.ReadAsync<ExampleResponse>(response);

        // Assert
        result.Metadata.Should().Be(ApiResponseMetadata.Empty);
    }

    [Fact]
    public async Task Given_PagedArrayAndTotal_When_ReadingResponse_Then_ReturnsPaginationMetadata()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """[{"id":21,"name":"Page item"}]""");
        response.Headers.Add(ApiResponseHeaderReader.TotalCount, "47");

        // Act
        var result = await reader.Value.ReadPagedListAsync<ExampleResponse>(
            response,
            page: 2,
            pageSize: 20);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.Items.Should().ContainSingle();
        result.Value.Pagination.Should().Be(new PaginationMetadata(2, 20, 47));
        result.Value.Pagination.TotalPages.Should().Be(3);
    }

    [Fact]
    public async Task Given_PagedArrayWithoutTotal_When_ReadingResponse_Then_ReturnsContractError()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """[{"id":1,"name":"Only item"}]""");

        // Act
        var result = await reader.Value.ReadPagedListAsync<ExampleResponse>(
            response,
            page: 1,
            pageSize: 20);

        // Assert
        result.Error!.Type.Should().Be(ApiErrorType.Contract);
        result.Error.Message.Should().Contain(ApiResponseHeaderReader.TotalCount);
        result.Value.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("2147483648")]
    public async Task Given_InvalidTotalHeader_When_ReadingPagedResponse_Then_ReturnsContractError(
        string totalCount)
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(HttpStatusCode.OK, "[]");
        response.Headers.TryAddWithoutValidation(ApiResponseHeaderReader.TotalCount, totalCount);

        // Act
        var result = await reader.Value.ReadPagedListAsync<ExampleResponse>(
            response,
            page: 3,
            pageSize: 10);

        // Assert
        result.Error!.Type.Should().Be(ApiErrorType.Contract);
    }

    [Fact]
    public async Task Given_OffersArrayWithoutPaginationHeader_When_ReadingUnpaginatedList_Then_Succeeds()
    {
        // Arrange
        using var reader = CreateReader();
        using var response = JsonResponse(HttpStatusCode.OK, "[]");

        // Act
        var result = await reader.Value.ReadUnpaginatedListAsync<ExampleResponse>(response);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Given_NetworkFailure_When_SendingRequest_Then_ReturnsSafeNetworkError()
    {
        // Arrange
        using var reader = CreateReader((_, _) =>
            throw new HttpRequestException("token=secret cv=private"));
        using var request = new HttpRequestMessage(HttpMethod.Get, "offers");

        // Act
        var result = await reader.Value.SendAsync<ExampleResponse>(request);

        // Assert
        result.Error!.Type.Should().Be(ApiErrorType.Network);
        result.Error.Message.Should().Be("The API could not be reached.");
        result.Error.Message.Should().NotContain("secret");
    }

    [Fact]
    public async Task Given_Cancellation_When_SendingRequest_Then_PropagatesCancellationToken()
    {
        // Arrange
        CancellationToken observedToken = default;
        using var reader = CreateReader(async (_, cancellationToken) =>
        {
            observedToken = cancellationToken;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "offers");
        using var cancellationSource = new CancellationTokenSource();

        // Act
        var operation = reader.Value.SendAsync<ExampleResponse>(
            request,
            cancellationSource.Token);
        cancellationSource.Cancel();
        var act = async () => await operation;

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        observedToken.CanBeCanceled.Should().BeTrue();
        observedToken.IsCancellationRequested.Should().BeTrue();
    }

    private static OwnedReader CreateReader(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? responseFactory = null)
    {
        responseFactory ??= (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        var handler = new StubHttpMessageHandler(responseFactory);
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://internhub.test/api/v1/")
        };
        return new OwnedReader(client, new HttpResponseReader(client));
    }

    private static HttpResponseMessage JsonResponse(
        HttpStatusCode statusCode,
        string json,
        string mediaType = "application/json") =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, mediaType)
        };

    private sealed record ExampleResponse(int Id, string Name);

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory) :
        HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responseFactory(request, cancellationToken);
    }

    private sealed class OwnedReader(
        HttpClient client,
        HttpResponseReader value) : IDisposable
    {
        public HttpResponseReader Value { get; } = value;

        public void Dispose()
        {
            client.Dispose();
        }
    }
}
