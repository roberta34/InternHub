using System.Globalization;
using System.Net.Http.Headers;

namespace InternHub.Web.Shell.Api;

public static class ApiResponseHeaderReader
{
    public const string TotalCount = "X-Total-Count";
    public const string AiProvider = "X-InternHub-AI-Provider";
    public const string AiFallback = "X-InternHub-AI-Fallback";
    public const string AiHistory = "X-InternHub-AI-History";

    private const int MaxMetadataLength = 64;

    private static readonly IReadOnlySet<string> KnownHistoryValues = new HashSet<string>(
        ["saved", "not-requested", "failed"],
        StringComparer.OrdinalIgnoreCase);

    public static ApiResponseMetadata ReadMetadata(HttpResponseHeaders headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var provider = ReadSingleSafeValue(headers, AiProvider);
        var fallbackValue = ReadSingleSafeValue(headers, AiFallback);
        var history = ReadSingleSafeValue(headers, AiHistory);

        bool? fallback = bool.TryParse(fallbackValue, out var parsedFallback)
            ? parsedFallback
            : null;

        if (history is not null && !KnownHistoryValues.Contains(history))
        {
            history = null;
        }

        return new ApiResponseMetadata(provider, fallback, history?.ToLowerInvariant());
    }

    public static bool TryReadTotalCount(HttpResponseHeaders headers, out int totalCount)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var value = ReadSingleSafeValue(headers, TotalCount);
        return int.TryParse(
            value,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out totalCount) && totalCount >= 0;
    }

    private static string? ReadSingleSafeValue(HttpResponseHeaders headers, string name)
    {
        if (!headers.TryGetValues(name, out var values))
        {
            return null;
        }

        using var enumerator = values.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            return null;
        }

        var value = enumerator.Current?.Trim();
        if (enumerator.MoveNext() ||
            string.IsNullOrEmpty(value) ||
            value.Length > MaxMetadataLength ||
            value.Any(char.IsControl))
        {
            return null;
        }

        return value;
    }
}
