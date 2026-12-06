namespace InternHub.Web.Shell.Authentication;

public sealed record CurrentUserState(
    bool IsAuthenticated,
    string? DisplayName,
    UserRole? Role,
    Guid? AccountId = null,
    Guid? StudentId = null,
    Guid? RecruiterId = null,
    string? Email = null)
{
    public static CurrentUserState Anonymous { get; } = new(false, null, null);
}
