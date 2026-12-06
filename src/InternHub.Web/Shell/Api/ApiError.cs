using System.Net;

namespace InternHub.Web.Shell.Api;

public sealed record ApiError(
    ApiErrorType Type,
    string Message,
    HttpStatusCode? StatusCode = null);
