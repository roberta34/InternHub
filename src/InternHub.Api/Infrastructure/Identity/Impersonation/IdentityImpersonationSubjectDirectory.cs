using InternHub.Api.Domain.Auth;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.AspNetCore.Identity;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class IdentityImpersonationSubjectDirectory(
    UserManager<ApplicationUser> users) : IImpersonationSubjectDirectory
{
    public async Task<ImpersonationSubjectInfo?> FindByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (userId == Guid.Empty)
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId.ToString("D"));
        if (user is null)
        {
            return null;
        }

        var roles = await users.GetRolesAsync(user);
        return new ImpersonationSubjectInfo(
            user.Id,
            user.StudentId,
            user.RecruiterId,
            roles.ToArray());
    }
}
