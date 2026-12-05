using System.Text.Json;
using Microsoft.JSInterop;

namespace InternHub.Web.Shell.Authentication;

public sealed class SessionStorageTokenStore(IJSRuntime jsRuntime) : ITokenStore
{
    public const string StorageKey = "internhub.auth.session";

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IJSRuntime _jsRuntime = jsRuntime;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<StoredAccessToken?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var json = await InvokeGetAsync(cancellationToken);
            if (json is null)
            {
                return null;
            }

            var token = JsonSerializer.Deserialize<StoredAccessToken>(json, JsonOptions);
            if (token is null ||
                string.IsNullOrWhiteSpace(token.AccessToken) ||
                !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
                token.ExpiresAt == default)
            {
                throw new InvalidDataException("The saved authentication session is invalid.");
            }

            return token;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(
        StoredAccessToken token,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (string.IsNullOrWhiteSpace(token.AccessToken) ||
            !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            token.ExpiresAt == default)
        {
            throw new ArgumentException("Only a valid access token can be stored.", nameof(token));
        }

        var json = JsonSerializer.Serialize(token, JsonOptions);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await InvokeVoidAsync(
                "sessionStorage.setItem",
                cancellationToken,
                StorageKey,
                json);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await InvokeVoidAsync(
                "sessionStorage.removeItem",
                cancellationToken,
                StorageKey);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ClearIfCurrentAsync(
        string expectedAccessToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedAccessToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var json = await InvokeGetAsync(cancellationToken);
            var current = json is null
                ? null
                : JsonSerializer.Deserialize<StoredAccessToken>(json, JsonOptions);

            if (current is null ||
                !string.Equals(current.AccessToken, expectedAccessToken, StringComparison.Ordinal))
            {
                return false;
            }

            await InvokeVoidAsync(
                "sessionStorage.removeItem",
                cancellationToken,
                StorageKey);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> InvokeGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _jsRuntime.InvokeAsync<string?>(
                "sessionStorage.getItem",
                cancellationToken,
                StorageKey);
        }
        catch (JSException exception)
        {
            throw new InvalidOperationException("Could not read the authentication session.", exception);
        }
    }

    private async Task InvokeVoidAsync(
        string identifier,
        CancellationToken cancellationToken,
        params object?[] args)
    {
        try
        {
            await _jsRuntime.InvokeVoidAsync(identifier, cancellationToken, args);
        }
        catch (JSException exception)
        {
            throw new InvalidOperationException("Could not update the authentication session.", exception);
        }
    }
}
