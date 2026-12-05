using System.Text.Json;
using FluentAssertions;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class SessionStorageTokenStoreTests
{
    [Fact]
    public async Task GivenToken_WhenSavedAndLoaded_ThenPersistsOnlyAccessTokenAndMetadata()
    {
        var jsRuntime = new InMemoryJsRuntime();
        var tokenStore = new SessionStorageTokenStore(jsRuntime);
        var token = new StoredAccessToken(
            "opaque-access-token",
            "Bearer",
            DateTimeOffset.Parse("2030-01-02T03:04:05+00:00"));

        await tokenStore.SaveAsync(token);
        var loaded = await tokenStore.GetAsync();

        loaded.Should().Be(token);
        jsRuntime.Storage.Should().ContainKey(SessionStorageTokenStore.StorageKey);
        using var storedJson = JsonDocument.Parse(jsRuntime.Storage[SessionStorageTokenStore.StorageKey]);
        storedJson.RootElement.EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo("accessToken", "tokenType", "expiresAt");
        jsRuntime.Storage[SessionStorageTokenStore.StorageKey]
            .Should().NotContain("refreshToken", "password", "cv");
    }

    [Fact]
    public async Task GivenSavedToken_WhenCleared_ThenRemovesSessionStorageEntry()
    {
        var jsRuntime = new InMemoryJsRuntime();
        var tokenStore = new SessionStorageTokenStore(jsRuntime);
        await tokenStore.SaveAsync(new StoredAccessToken(
            "opaque-access-token",
            "Bearer",
            DateTimeOffset.UtcNow.AddHours(1)));

        await tokenStore.ClearAsync();

        jsRuntime.Storage.Should().NotContainKey(SessionStorageTokenStore.StorageKey);
        (await tokenStore.GetAsync()).Should().BeNull();
    }

    [Fact]
    public async Task GivenDifferentCurrentToken_WhenConditionalClear_ThenPreservesNewSession()
    {
        var jsRuntime = new InMemoryJsRuntime();
        var tokenStore = new SessionStorageTokenStore(jsRuntime);
        await tokenStore.SaveAsync(new StoredAccessToken(
            "new-token",
            "Bearer",
            DateTimeOffset.UtcNow.AddHours(1)));

        var cleared = await tokenStore.ClearIfCurrentAsync("stale-token");

        cleared.Should().BeFalse();
        (await tokenStore.GetAsync())!.AccessToken.Should().Be("new-token");
    }
}
