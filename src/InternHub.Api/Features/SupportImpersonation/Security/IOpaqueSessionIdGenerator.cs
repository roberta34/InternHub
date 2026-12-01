namespace InternHub.Api.Features.SupportImpersonation.Security;

public interface IOpaqueSessionIdGenerator
{
    string Generate();
}
