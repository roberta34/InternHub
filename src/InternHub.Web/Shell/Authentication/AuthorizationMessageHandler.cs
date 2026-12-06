using System.Net;
using System.Net.Http.Headers;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Shell.Authentication;

public sealed class AuthorizationMessageHandler : DelegatingHandler
{
    private static readonly HashSet<string> StaticAssetExtensions = new(
        [".css", ".gif", ".html", ".ico", ".jpeg", ".jpg", ".js", ".map", ".png", ".svg", ".ttf", ".wasm", ".webp", ".woff", ".woff2"],
        StringComparer.OrdinalIgnoreCase);

    private readonly ITokenStore _tokenStore;
    private readonly ICurrentUserContext _currentUserContext;
    private readonly ApiClientOptions _options;

    public AuthorizationMessageHandler(
        ITokenStore tokenStore,
        ICurrentUserContext currentUserContext,
        ApiClientOptions options,
        HttpMessageHandler? innerHandler = null) : base(innerHandler ?? new HttpClientHandler())
    {
        _tokenStore = tokenStore;
        _currentUserContext = currentUserContext;
        _options = options;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsProtectedApiRequest(request))
        {
            if (request.Headers.Authorization?.Scheme.Equals(
                    "Bearer",
                    StringComparison.OrdinalIgnoreCase) == true)
            {
                request.Headers.Authorization = null;
            }

            return await base.SendAsync(request, cancellationToken);
        }

        var token = await _tokenStore.GetAsync(cancellationToken);
        string? attachedToken = null;
        if (token is not null)
        {
            if (IsExpiredOrInvalid(token))
            {
                if (await _tokenStore.ClearIfCurrentAsync(token.AccessToken, cancellationToken))
                {
                    ClearCurrentUser();
                }
            }
            else
            {
                request.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", token.AccessToken);
                attachedToken = token.AccessToken;
            }
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (attachedToken is not null)
            {
                if (await _tokenStore.ClearIfCurrentAsync(attachedToken, cancellationToken))
                {
                    ClearCurrentUser();
                }
            }
            else if (await _tokenStore.GetAsync(cancellationToken) is null)
            {
                ClearCurrentUser();
            }
        }

        return response;
    }

    private bool IsProtectedApiRequest(HttpRequestMessage request)
    {
        if (request.RequestUri is null)
        {
            return false;
        }

        var target = request.RequestUri.IsAbsoluteUri
            ? request.RequestUri
            : new Uri(_options.BaseAddress, request.RequestUri);
        var apiBasePath = _options.BaseAddress.AbsolutePath.EndsWith('/', StringComparison.Ordinal)
            ? _options.BaseAddress.AbsolutePath
            : _options.BaseAddress.AbsolutePath + '/';
        if (!HasSameOrigin(_options.BaseAddress, target) ||
            !target.AbsolutePath.StartsWith(
                apiBasePath,
                StringComparison.Ordinal))
        {
            return false;
        }

        var apiPath = Uri.UnescapeDataString(
            target.AbsolutePath[apiBasePath.Length..]).TrimEnd('/');
        var lastSegment = apiPath[(apiPath.LastIndexOf('/') + 1)..];
        var extension = Path.GetExtension(lastSegment);
        return apiPath.Length > 0 &&
            !StaticAssetExtensions.Contains(extension) &&
            !string.Equals(apiPath, "auth/login", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(apiPath, "auth/register-student", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasSameOrigin(Uri expected, Uri target) =>
        string.Equals(expected.Scheme, target.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(expected.Host, target.Host, StringComparison.OrdinalIgnoreCase) &&
        expected.Port == target.Port;

    private static bool IsExpiredOrInvalid(StoredAccessToken token) =>
        string.IsNullOrWhiteSpace(token.AccessToken) ||
        token.AccessToken.Any(char.IsControl) ||
        token.AccessToken.Any(char.IsWhiteSpace) ||
        !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
        token.ExpiresAt == default ||
        token.ExpiresAt <= DateTimeOffset.UtcNow;

    private void ClearCurrentUser()
    {
        if (_currentUserContext is AuthenticatedCurrentUserContext mutableContext)
        {
            mutableContext.Clear();
        }
    }
}
