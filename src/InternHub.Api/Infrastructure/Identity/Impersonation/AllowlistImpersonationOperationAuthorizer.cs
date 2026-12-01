using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Enforces a fixed, explicit read-only allowlist of support operations during impersonation.
/// All write HTTP methods and non-allowlisted operations are unconditionally denied.
/// </summary>
public sealed class AllowlistImpersonationOperationAuthorizer : IImpersonationOperationAuthorizer
{
    private static readonly HashSet<SupportImpersonationOperation> ReadOnlyAllowlist =
    [
        SupportImpersonationOperation.ViewStudentProfile,
        SupportImpersonationOperation.ViewStudentCandidacies,
        SupportImpersonationOperation.ViewStudentCandidacySummary
    ];

    public IReadOnlyCollection<SupportImpersonationOperation> AllowedOperations => ReadOnlyAllowlist;

    public ImpersonationOperationDecision Authorize(
        SupportImpersonationOperation operation,
        string httpMethod)
    {
        if (string.IsNullOrWhiteSpace(httpMethod) || !HttpMethods.IsGet(httpMethod.Trim()))
        {
            return new ImpersonationOperationDecision(
                false,
                "Write or non-GET operations are forbidden during read-only support impersonation.");
        }

        if (!Enum.IsDefined(operation) || !ReadOnlyAllowlist.Contains(operation))
        {
            return new ImpersonationOperationDecision(
                false,
                $"Operation '{operation}' is not permitted in the read-only support impersonation allowlist.");
        }

        return new ImpersonationOperationDecision(true, "Operation is permitted by read-only allowlist.");
    }
}
