using System.Buffers.Text;
using System.Security.Cryptography;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class CryptoOpaqueSessionIdGenerator : IOpaqueSessionIdGenerator
{
    private const int EntropyBytes = 32;

    public string Generate()
    {
        Span<byte> buffer = stackalloc byte[EntropyBytes];
        RandomNumberGenerator.Fill(buffer);
        return Base64Url.EncodeToString(buffer);
    }
}
