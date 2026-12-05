namespace InternHub.Web.Shell.Api;

public sealed class ApiResult<T>
{
    private ApiResult(T? value, ApiError? error, ApiResponseMetadata metadata)
    {
        Value = value;
        Error = error;
        Metadata = metadata;
    }

    public bool IsSuccess => Error is null;

    public T? Value { get; }

    public ApiError? Error { get; }

    public ApiResponseMetadata Metadata { get; }

    public static ApiResult<T> Success(
        T value,
        ApiResponseMetadata? metadata = null) =>
        new(value, null, metadata ?? ApiResponseMetadata.Empty);

    public static ApiResult<T> Failure(
        ApiError error,
        ApiResponseMetadata? metadata = null)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(default, error, metadata ?? ApiResponseMetadata.Empty);
    }
}
