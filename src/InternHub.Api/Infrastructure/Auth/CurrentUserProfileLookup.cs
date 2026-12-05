using InternHub.Api.Features.Auth.GetCurrentUser;
using InternHub.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InternHub.Api.Infrastructure.Auth;

internal sealed class CurrentUserProfileLookup(InternHubDbContext db) : ICurrentUserProfileLookup
{
    public async Task<(string? FullName, string? Email)> FindAsync(
        Guid accountId, Guid? studentId, CancellationToken cancellationToken)
    {
        var email = await db.Users.Where(user => user.Id == accountId)
            .Select(user => user.Email)
            .SingleOrDefaultAsync(cancellationToken);
        var fullName = studentId is Guid id
            ? await db.Students.Where(student => student.Id == id)
                .Select(student => student.FullName)
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        return (fullName, email);
    }
}
