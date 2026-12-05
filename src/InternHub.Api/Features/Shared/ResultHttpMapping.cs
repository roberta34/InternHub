namespace InternHub.Api.Features.Shared;

public static class ResultHttpMapping
{
    // One entry per ResultStatus and no fallback: a status without an entry is a
    // programming error and surfaces as KeyNotFoundException.
    private static readonly IReadOnlyDictionary<ResultStatus, Func<string?, IResult>> FailureResponses =
        new Dictionary<ResultStatus, Func<string?, IResult>>
        {
            [ResultStatus.Success] = _ => throw new InvalidOperationException("Success is not a failure."),
            [ResultStatus.Validation] = error => Results.BadRequest(error),
            [ResultStatus.NotFound] = error => Results.NotFound(error),
            [ResultStatus.Conflict] = error => Results.Conflict(error),
            [ResultStatus.Unauthorized] = error =>
                Results.Json(error, statusCode: StatusCodes.Status401Unauthorized),
            [ResultStatus.Forbidden] = error =>
                Results.Json(error, statusCode: StatusCodes.Status403Forbidden),
            [ResultStatus.ServiceUnavailable] = error => Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                detail: error)
        };

    public static IResult ToFailure<T>(this Result<T> result) =>
        FailureResponses[result.Status](result.Error);
}
