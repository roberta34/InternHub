namespace InternHub.Api.Features.SupportImpersonation.Domain;

public enum ImpersonationSessionStatus
{
    Active = 0,
    Stopped = 1,
    Expired = 2,
    Revoked = 3
}
