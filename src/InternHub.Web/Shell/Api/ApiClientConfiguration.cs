using Microsoft.Extensions.Configuration;

namespace InternHub.Web.Shell.Api;

public static class ApiClientConfiguration
{
    public const string BaseUrlKey = "Api:BaseUrl";
    public const string UseMocksKey = "Api:UseMocks";
    public const string DefaultBaseUrl = "/api/v1/";

    public static ApiClientOptions Resolve(
        IConfiguration configuration,
        Uri applicationBaseAddress,
        bool allowMocks)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(applicationBaseAddress);

        if (!applicationBaseAddress.IsAbsoluteUri)
        {
            throw new InvalidOperationException("The application base address must be absolute.");
        }

        var configuredBaseUrl = configuration[BaseUrlKey];
        var relativeBaseUrl = string.IsNullOrWhiteSpace(configuredBaseUrl)
            ? DefaultBaseUrl
            : configuredBaseUrl.Trim();

        ValidateRelativeBaseUrl(relativeBaseUrl);

        if (!relativeBaseUrl.EndsWith('/', StringComparison.Ordinal))
        {
            relativeBaseUrl += '/';
        }

        var apiBaseAddress = new Uri(applicationBaseAddress, relativeBaseUrl);
        if (!HasSameOrigin(applicationBaseAddress, apiBaseAddress))
        {
            throw new InvalidOperationException("Api:BaseUrl must resolve to the application origin.");
        }

        var useMocks = ReadUseMocks(configuration);
        if (useMocks && !allowMocks)
        {
            throw new InvalidOperationException(
                "Api:UseMocks can be enabled only in Development or tests.");
        }

        return new ApiClientOptions(apiBaseAddress, useMocks);
    }

    private static void ValidateRelativeBaseUrl(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl) ||
            baseUrl.StartsWith("//", StringComparison.Ordinal) ||
            baseUrl.Contains('\\') ||
            baseUrl.Contains('?') ||
            baseUrl.Contains('#') ||
            baseUrl.Any(char.IsControl) ||
            ContainsUriScheme(baseUrl))
        {
            throw new InvalidOperationException(
                "Api:BaseUrl must be a same-origin relative path without query or fragment.");
        }
    }

    private static bool ContainsUriScheme(string baseUrl)
    {
        var colonIndex = baseUrl.IndexOf(':');
        if (colonIndex <= 0)
        {
            return false;
        }

        var firstSlashIndex = baseUrl.IndexOf('/');
        return firstSlashIndex < 0 || colonIndex < firstSlashIndex;
    }

    private static bool ReadUseMocks(IConfiguration configuration)
    {
        var configuredValue = configuration[UseMocksKey];
        if (string.IsNullOrWhiteSpace(configuredValue))
        {
            return false;
        }

        if (!bool.TryParse(configuredValue, out var useMocks))
        {
            throw new InvalidOperationException("Api:UseMocks must be true or false.");
        }

        return useMocks;
    }

    private static bool HasSameOrigin(Uri applicationBaseAddress, Uri apiBaseAddress) =>
        string.Equals(
            applicationBaseAddress.Scheme,
            apiBaseAddress.Scheme,
            StringComparison.OrdinalIgnoreCase) &&
        string.Equals(
            applicationBaseAddress.Host,
            apiBaseAddress.Host,
            StringComparison.OrdinalIgnoreCase) &&
        applicationBaseAddress.Port == apiBaseAddress.Port;
}
