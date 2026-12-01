using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.Security;

public static class SpoofedHeaderDetector
{
    /// <summary>
    /// Returns the name of the first forbidden identity-spoofing header present on the request,
    /// without reading or exposing header values.
    /// </summary>
    public static string? DetectForbiddenHeader(IHeaderDictionary? headers)
    {
        if (headers is null || headers.Count == 0)
        {
            return null;
        }

        foreach (var headerName in ImpersonationSecurityConstants.ForbiddenSpoofingHeaders)
        {
            if (headers.ContainsKey(headerName))
            {
                return headerName;
            }
        }

        return null;
    }
}
