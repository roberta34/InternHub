namespace InternHub.Api.Features.SupportImpersonation.Domain;

public enum ImpersonationAuditOutcome
{
    Allowed = 0,
    Denied = 1,
    Expired = 2,
    Revoked = 3
}
