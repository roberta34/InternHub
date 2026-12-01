using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.Identity.Impersonation;

namespace InternHub.Api.Features.SupportImpersonation;

public sealed class SupportImpersonationModule : IFeatureModule
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddSupportImpersonation();
    }

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapSupportImpersonationEndpoints();
    }
}
