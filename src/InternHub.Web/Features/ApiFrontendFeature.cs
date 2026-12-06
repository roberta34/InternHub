using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Api;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Web.Features;

public sealed class ApiFrontendFeature(ApiClientOptions options) : IFrontendFeature
{
    public void RegisterServices(IServiceCollection services)
    {
        services.TryAddSingleton(options);
        services.TryAddScoped<ITokenStore, SessionStorageTokenStore>();
        services.TryAddScoped(serviceProvider => new HttpClient(
            new AuthorizationMessageHandler(
                serviceProvider.GetRequiredService<ITokenStore>(),
                serviceProvider.GetRequiredService<ICurrentUserContext>(),
                serviceProvider.GetRequiredService<ApiClientOptions>()))
        {
            BaseAddress = serviceProvider.GetRequiredService<ApiClientOptions>().BaseAddress
        });
        services.TryAddScoped<HttpResponseReader>();
    }
}
