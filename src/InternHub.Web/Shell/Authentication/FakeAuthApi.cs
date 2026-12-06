using System.Net;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public sealed class FakeAuthApi : IAuthApi
{
    private const string DemoEmail = "student01@demo.test";
    private const string DemoPassword = "mock-only-demo-password";

    private static readonly CurrentUserResponse DemoStudent = new(
        Guid.Parse("17070001-0000-4000-8000-000000000001"),
        "Student",
        Guid.Parse("17070002-0000-4000-8000-000000000001"),
        null,
        "Demo Student 01",
        DemoEmail);

    public Task<ApiResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        return string.Equals(request.Email, DemoEmail, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(request.Password, DemoPassword, StringComparison.Ordinal)
                ? Task.FromResult(ApiResult<LoginResponse>.Success(
                    new LoginResponse("Bearer", "mock-opaque-access-token", 3600, null)))
                : Task.FromResult(ApiResult<LoginResponse>.Failure(
                    new ApiError(
                        ApiErrorType.Unauthorized,
                        "The email or password is incorrect.",
                        HttpStatusCode.Unauthorized)));
    }

    public Task<ApiResult<RegisterStudentResponse>> RegisterStudentAsync(
        RegisterStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return Task.FromResult(ApiResult<RegisterStudentResponse>.Failure(
                new ApiError(ApiErrorType.Validation, "The request is invalid.", HttpStatusCode.BadRequest)));
        }

        return Task.FromResult(ApiResult<RegisterStudentResponse>.Success(
            new RegisterStudentResponse(
                Guid.Parse("2e465fc2-f235-498b-956a-f974d19b55de"),
                Guid.Parse("59d79c80-6a7f-4ad4-9fb9-234423bd215f"),
                request.Email,
                "Student")));
    }

    public Task<ApiResult<CurrentUserResponse>> GetCurrentUserAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ApiResult<CurrentUserResponse>.Success(DemoStudent));
    }
}
