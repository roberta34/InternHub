namespace InternHub.Api.Features.SupportImpersonation.Security;

public sealed record ImpersonationSubjectInfo(
    Guid UserId,
    Guid? StudentId,
    Guid? RecruiterId,
    IReadOnlyList<string> Roles)
{
    public bool HasRole(string roleName) =>
        Roles.Any(role => string.Equals(role, roleName, StringComparison.OrdinalIgnoreCase));
}

public interface IImpersonationSubjectDirectory
{
    Task<ImpersonationSubjectInfo?> FindByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
