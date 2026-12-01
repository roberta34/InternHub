using InternHub.Api.Features.SupportImpersonation.Domain;

namespace InternHub.Api.Features.SupportImpersonation.Security;

public sealed record ImpersonationOperationDecision(
    bool IsAllowed,
    string Reason);

public interface IImpersonationOperationAuthorizer
{
    ImpersonationOperationDecision Authorize(
        SupportImpersonationOperation operation,
        string httpMethod);

    IReadOnlyCollection<SupportImpersonationOperation> AllowedOperations { get; }
}
