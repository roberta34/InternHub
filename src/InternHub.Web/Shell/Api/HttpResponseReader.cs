using System.Net;
using System.Text;
using System.Text.Json;

namespace InternHub.Web.Shell.Api;

public sealed class HttpResponseReader(HttpClient httpClient)
{
    private const int MaxErrorMessageLength = 512;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient = httpClient;

    public Task<ApiResult<T>> SendAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default) =>
        SendCoreAsync(request, ReadAsync<T>, cancellationToken);

    public Task<ApiResult<T>> SendCreatedAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default) =>
        SendCoreAsync(request, ReadCreatedAsync<T>, cancellationToken);

    public Task<ApiResult<ApiNoContent>> SendNoContentAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default) =>
        SendCoreAsync(request, ReadNoContentAsync, cancellationToken);

    public Task<ApiResult<IReadOnlyList<T>>> SendUnpaginatedListAsync<T>(
        HttpRequestMessage request,
        CancellationToken cancellationToken = default) =>
        SendCoreAsync(request, ReadUnpaginatedListAsync<T>, cancellationToken);

    public Task<ApiResult<PagedList<T>>> SendPagedListAsync<T>(
        HttpRequestMessage request,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ValidatePagination(page, pageSize);
        return SendCoreAsync(
            request,
            (response, token) => ReadPagedListAsync<T>(response, page, pageSize, token),
            cancellationToken);
    }

    public async Task<ApiResult<T>> ReadAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        var metadata = ApiResponseHeaderReader.ReadMetadata(response.Headers);

        if (!response.IsSuccessStatusCode)
        {
            return await ReadFailureAsync<T>(response, metadata, cancellationToken);
        }

        if (response.StatusCode is not HttpStatusCode.OK and not HttpStatusCode.Created)
        {
            return UnexpectedSuccessStatus<T>(response.StatusCode, metadata);
        }

        return await ReadJsonAsync<T>(response, metadata, cancellationToken);
    }

    public async Task<ApiResult<T>> ReadCreatedAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        var metadata = ApiResponseHeaderReader.ReadMetadata(response.Headers);

        if (!response.IsSuccessStatusCode)
        {
            return await ReadFailureAsync<T>(response, metadata, cancellationToken);
        }

        if (response.StatusCode != HttpStatusCode.Created)
        {
            return UnexpectedSuccessStatus<T>(response.StatusCode, metadata);
        }

        return await ReadJsonAsync<T>(response, metadata, cancellationToken);
    }

    public async Task<ApiResult<ApiNoContent>> ReadNoContentAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        var metadata = ApiResponseHeaderReader.ReadMetadata(response.Headers);

        if (!response.IsSuccessStatusCode)
        {
            return await ReadFailureAsync<ApiNoContent>(response, metadata, cancellationToken);
        }

        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            return UnexpectedSuccessStatus<ApiNoContent>(response.StatusCode, metadata);
        }

        return ApiResult<ApiNoContent>.Success(ApiNoContent.Value, metadata);
    }

    public async Task<ApiResult<IReadOnlyList<T>>> ReadUnpaginatedListAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        var metadata = ApiResponseHeaderReader.ReadMetadata(response.Headers);

        if (!response.IsSuccessStatusCode)
        {
            return await ReadFailureAsync<IReadOnlyList<T>>(
                response,
                metadata,
                cancellationToken);
        }

        if (response.StatusCode is not HttpStatusCode.OK and not HttpStatusCode.Created)
        {
            return UnexpectedSuccessStatus<IReadOnlyList<T>>(response.StatusCode, metadata);
        }

        var items = await ReadJsonAsync<T[]>(response, metadata, cancellationToken);
        return items.IsSuccess
            ? ApiResult<IReadOnlyList<T>>.Success(items.Value!, metadata)
            : ApiResult<IReadOnlyList<T>>.Failure(items.Error!, metadata);
    }

    public async Task<ApiResult<PagedList<T>>> ReadPagedListAsync<T>(
        HttpResponseMessage response,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ValidatePagination(page, pageSize);
        ArgumentNullException.ThrowIfNull(response);
        var metadata = ApiResponseHeaderReader.ReadMetadata(response.Headers);

        if (!response.IsSuccessStatusCode)
        {
            return await ReadFailureAsync<PagedList<T>>(
                response,
                metadata,
                cancellationToken);
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            return UnexpectedSuccessStatus<PagedList<T>>(response.StatusCode, metadata);
        }

        var items = await ReadJsonAsync<T[]>(response, metadata, cancellationToken);
        if (!items.IsSuccess)
        {
            return ApiResult<PagedList<T>>.Failure(items.Error!, metadata);
        }

        if (!ApiResponseHeaderReader.TryReadTotalCount(response.Headers, out var totalCount))
        {
            return ApiResult<PagedList<T>>.Failure(
                new ApiError(
                    ApiErrorType.Contract,
                    "The paginated response is missing a valid X-Total-Count header.",
                    response.StatusCode),
                metadata);
        }

        var pagination = new PaginationMetadata(page, pageSize, totalCount);
        return ApiResult<PagedList<T>>.Success(
            new PagedList<T>(items.Value!, pagination),
            metadata);
    }

    private async Task<ApiResult<T>> SendCoreAsync<T>(
        HttpRequestMessage request,
        Func<HttpResponseMessage, CancellationToken, Task<ApiResult<T>>> readResponse,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            return await readResponse(response, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            return NetworkFailure<T>();
        }
        catch (IOException)
        {
            return NetworkFailure<T>();
        }
        catch (OperationCanceledException)
        {
            return NetworkFailure<T>();
        }
    }

    private static async Task<ApiResult<T>> ReadJsonAsync<T>(
        HttpResponseMessage response,
        ApiResponseMetadata metadata,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var value = await JsonSerializer.DeserializeAsync<T>(
                stream,
                JsonOptions,
                cancellationToken);

            if (value is null)
            {
                return InvalidResponse<T>(response.StatusCode, metadata);
            }

            return ApiResult<T>.Success(value, metadata);
        }
        catch (JsonException)
        {
            return InvalidResponse<T>(response.StatusCode, metadata);
        }
        catch (NotSupportedException)
        {
            return InvalidResponse<T>(response.StatusCode, metadata);
        }
    }

    private static async Task<ApiResult<T>> ReadFailureAsync<T>(
        HttpResponseMessage response,
        ApiResponseMetadata metadata,
        CancellationToken cancellationToken)
    {
        var errorType = MapErrorType(response.StatusCode);
        var fallbackMessage = DefaultErrorMessage(errorType);
        var message = await TryReadErrorMessageAsync(
            response.Content,
            fallbackMessage,
            cancellationToken);

        return ApiResult<T>.Failure(
            new ApiError(errorType, message, response.StatusCode),
            metadata);
    }

    private static async Task<string> TryReadErrorMessageAsync(
        HttpContent content,
        string fallbackMessage,
        CancellationToken cancellationToken)
    {
        string body;

        try
        {
            body = await content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return fallbackMessage;
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return fallbackMessage;
        }

        var mediaType = content.Headers.ContentType?.MediaType;
        var isJson = mediaType is not null &&
            (mediaType.EndsWith("/json", StringComparison.OrdinalIgnoreCase) ||
             mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

        if (isJson)
        {
            return TryReadJsonError(body, out var jsonMessage)
                ? SanitizeMessage(jsonMessage, fallbackMessage)
                : fallbackMessage;
        }

        return SanitizeMessage(body, fallbackMessage);
    }

    private static bool TryReadJsonError(string body, out string? message)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.String)
            {
                message = root.GetString();
                return true;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                message = ReadStringProperty(root, "detail") ??
                    ReadStringProperty(root, "title");
                return message is not null;
            }
        }
        catch (JsonException)
        {
            // Malformed error payloads fall back to a status-specific safe message.
        }

        message = null;
        return false;
    }

    private static string? ReadStringProperty(JsonElement element, string propertyName)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase) &&
                property.Value.ValueKind == JsonValueKind.String)
            {
                return property.Value.GetString();
            }
        }

        return null;
    }

    private static string SanitizeMessage(string? message, string fallbackMessage)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return fallbackMessage;
        }

        var trimmed = message.Trim();
        var builder = new StringBuilder(Math.Min(trimmed.Length, MaxErrorMessageLength));

        foreach (var character in trimmed)
        {
            if (builder.Length == MaxErrorMessageLength)
            {
                break;
            }

            builder.Append(char.IsControl(character) ? ' ' : character);
        }

        var sanitized = builder.ToString().Trim();
        return sanitized.Length == 0 ? fallbackMessage : sanitized;
    }

    private static ApiResult<T> InvalidResponse<T>(
        HttpStatusCode statusCode,
        ApiResponseMetadata metadata) =>
        ApiResult<T>.Failure(
            new ApiError(
                ApiErrorType.InvalidResponse,
                "The API returned an invalid response.",
                statusCode),
            metadata);

    private static ApiResult<T> UnexpectedSuccessStatus<T>(
        HttpStatusCode statusCode,
        ApiResponseMetadata metadata) =>
        ApiResult<T>.Failure(
            new ApiError(
                ApiErrorType.Contract,
                "The API returned an unexpected success status.",
                statusCode),
            metadata);

    private static ApiResult<T> NetworkFailure<T>() =>
        ApiResult<T>.Failure(new ApiError(
            ApiErrorType.Network,
            "The API could not be reached."));

    private static ApiErrorType MapErrorType(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.BadRequest => ApiErrorType.Validation,
        HttpStatusCode.Unauthorized => ApiErrorType.Unauthorized,
        HttpStatusCode.Forbidden => ApiErrorType.Forbidden,
        HttpStatusCode.NotFound => ApiErrorType.NotFound,
        HttpStatusCode.Conflict => ApiErrorType.Conflict,
        HttpStatusCode.ServiceUnavailable => ApiErrorType.ServiceUnavailable,
        _ => ApiErrorType.UnexpectedStatus
    };

    private static string DefaultErrorMessage(ApiErrorType errorType) => errorType switch
    {
        ApiErrorType.Validation => "The request is invalid.",
        ApiErrorType.Unauthorized => "Authentication is required.",
        ApiErrorType.Forbidden => "Access is forbidden.",
        ApiErrorType.NotFound => "The requested resource was not found.",
        ApiErrorType.Conflict => "The request conflicts with the current resource state.",
        ApiErrorType.ServiceUnavailable => "The service is temporarily unavailable.",
        _ => "The API returned an unexpected status."
    };

    private static void ValidatePagination(int page, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
    }
}
