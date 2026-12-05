namespace InternHub.Api.Features.Auth.GetCurrentUser;

public interface ICurrentUserProfileLookup
{
    Task<(string? FullName, string? Email)> FindAsync(
        Guid accountId, Guid? studentId, CancellationToken cancellationToken);
}
