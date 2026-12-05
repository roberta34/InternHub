using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public static class CurrentUserProfileMapper
{
    public static ApiResult<CurrentUserState> Map(CurrentUserResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.AccountId == Guid.Empty ||
            response.StudentId == Guid.Empty ||
            response.RecruiterId == Guid.Empty)
        {
            return InvalidIdentity();
        }

        var role = response.Role switch
        {
            "Student" => UserRole.Student,
            "Recruiter" => UserRole.Recruiter,
            "Admin" => UserRole.Admin,
            _ => (UserRole?)null
        };
        if (role is null)
        {
            return InvalidIdentity();
        }

        var roleIdentityIsValid = role.Value switch
        {
            UserRole.Student => response.StudentId is not null && response.RecruiterId is null,
            UserRole.Recruiter => response.StudentId is null && response.RecruiterId is not null,
            UserRole.Admin => response.StudentId is null && response.RecruiterId is null,
            _ => false
        };

        if (!roleIdentityIsValid)
        {
            return InvalidIdentity();
        }

        var displayName = string.IsNullOrWhiteSpace(response.FullName)
            ? response.Email
            : response.FullName;
        displayName = string.IsNullOrWhiteSpace(displayName) ? role.Value.ToString() : displayName;

        return ApiResult<CurrentUserState>.Success(new CurrentUserState(
            true,
            displayName,
            role,
            response.AccountId,
            response.StudentId,
            response.RecruiterId,
            response.Email));
    }

    private static ApiResult<CurrentUserState> InvalidIdentity() =>
        ApiResult<CurrentUserState>.Failure(new ApiError(
            ApiErrorType.Contract,
            "The API returned an invalid authenticated identity."));
}
