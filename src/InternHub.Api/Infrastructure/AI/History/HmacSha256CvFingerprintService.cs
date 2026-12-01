using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Api.Infrastructure.AI.History;

public sealed class HmacSha256CvFingerprintService : ICvFingerprintService, IDisposable
{
    private const string ConfigurationSection = "AIHistory:Fingerprint";
    private const int MinimumKeyLengthBytes = 32;

    private readonly Lazy<KeyRing> _keyRing;
    private bool _disposed;

    public HmacSha256CvFingerprintService(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _keyRing = new Lazy<KeyRing>(
            () => LoadKeyRing(configuration),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public int CurrentKeyVersion
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _keyRing.Value.CurrentKeyVersion;
        }
    }

    public CvFingerprint CreateFingerprint(string cvContent) =>
        CreateFingerprint(cvContent, CurrentKeyVersion);

    public CvFingerprint CreateFingerprint(string cvContent, int keyVersion)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(cvContent))
        {
            throw new ArgumentException(
                "CV content must not be null, empty, or whitespace.",
                nameof(cvContent));
        }

        var keyRing = _keyRing.Value;

        if (!keyRing.Keys.TryGetValue(keyVersion, out var key))
        {
            throw new ArgumentOutOfRangeException(
                nameof(keyVersion),
                "The requested AI history fingerprint key version is unavailable.");
        }

        var contentBytes = Encoding.UTF8.GetBytes(cvContent);
        byte[]? hash = null;

        try
        {
            hash = HMACSHA256.HashData(key, contentBytes);
            return new CvFingerprint(
                Convert.ToHexString(hash).ToLowerInvariant(),
                keyVersion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contentBytes);

            if (hash is not null)
            {
                CryptographicOperations.ZeroMemory(hash);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_keyRing.IsValueCreated)
        {
            ClearKeys(_keyRing.Value.Keys);
        }

        _disposed = true;
    }

    private static KeyRing LoadKeyRing(IConfiguration configuration)
    {
        var section = configuration.GetSection(ConfigurationSection);
        var keySection = section.GetSection("Keys");
        var keys = new Dictionary<int, byte[]>();

        foreach (var keyEntry in keySection.GetChildren())
        {
            if (!int.TryParse(keyEntry.Key, out var keyVersion) || keyVersion <= 0)
            {
                ClearKeys(keys);
                throw new InvalidOperationException(
                    "AI history fingerprint key versions must be positive integers.");
            }

            var encodedKey = keyEntry.Value;

            if (string.IsNullOrWhiteSpace(encodedKey))
            {
                ClearKeys(keys);
                throw new InvalidOperationException(
                    "An AI history fingerprint key is missing.");
            }

            byte[] key;

            try
            {
                key = Convert.FromBase64String(encodedKey);
            }
            catch (FormatException)
            {
                ClearKeys(keys);
                throw new InvalidOperationException(
                    "An AI history fingerprint key is not valid Base64.");
            }

            if (key.Length < MinimumKeyLengthBytes)
            {
                CryptographicOperations.ZeroMemory(key);
                ClearKeys(keys);
                throw new InvalidOperationException(
                    "Each AI history fingerprint key must contain at least 256 bits.");
            }

            keys.Add(keyVersion, key);
        }

        if (keys.Count == 0)
        {
            throw new InvalidOperationException(
                "AI history fingerprint keys are not configured.");
        }

        var currentKeyVersionValue = section["CurrentKeyVersion"];

        if (!int.TryParse(currentKeyVersionValue, out var currentKeyVersion) ||
            currentKeyVersion <= 0 ||
            !keys.ContainsKey(currentKeyVersion))
        {
            ClearKeys(keys);
            throw new InvalidOperationException(
                "The current AI history fingerprint key version is missing or unavailable.");
        }

        return new KeyRing(keys, currentKeyVersion);
    }

    private static void ClearKeys(Dictionary<int, byte[]> keys)
    {
        foreach (var key in keys.Values)
        {
            CryptographicOperations.ZeroMemory(key);
        }

        keys.Clear();
    }

    private sealed record KeyRing(
        Dictionary<int, byte[]> Keys,
        int CurrentKeyVersion);
}

public static class CvFingerprintServiceCollectionExtensions
{
    public static IServiceCollection AddCvFingerprinting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<ICvFingerprintService>(
            new HmacSha256CvFingerprintService(configuration));

        return services;
    }
}
