namespace InternHub.Web.Shell.Authentication;

public interface ITokenStore
{
    Task<StoredAccessToken?> GetAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(
        StoredAccessToken token,
        CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);

    Task<bool> ClearIfCurrentAsync(
        string expectedAccessToken,
        CancellationToken cancellationToken = default);
}
