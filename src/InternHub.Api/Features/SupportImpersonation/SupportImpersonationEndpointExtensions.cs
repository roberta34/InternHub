using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Features.SupportImpersonation.StopImpersonation;

namespace InternHub.Api.Features.SupportImpersonation;

public static class SupportImpersonationEndpointExtensions
{
    public static RouteGroupBuilder MapSupportImpersonationEndpoints(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);

        StartImpersonation.Endpoint.Map(group);
        GetImpersonationSession.Endpoint.Map(group);
        StopImpersonation.Endpoint.Map(group);
        ReadImpersonatedStudentProfile.Endpoint.Map(group);
        ReadImpersonatedStudentCandidacies.Endpoint.Map(group);

        return group;
    }
}
