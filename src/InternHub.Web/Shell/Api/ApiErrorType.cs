namespace InternHub.Web.Shell.Api;

public enum ApiErrorType
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    ServiceUnavailable,
    Contract,
    InvalidResponse,
    Network,
    UnexpectedStatus
}
