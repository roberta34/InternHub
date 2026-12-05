using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.Persistence.DemoData;

namespace InternHub.Api.Features.DemoData;

public sealed class DemoDataModule : IFeatureModule
{
    public void RegisterServices(IServiceCollection services) =>
        services.AddScoped<IDemoDataSeeder, CommonDemoDataSeeder>();

    public void MapEndpoints(RouteGroupBuilder group)
    {
        // Demo data is initialized at startup.
    }
}
