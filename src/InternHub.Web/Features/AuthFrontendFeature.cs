using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Web.Features;

public sealed class AuthFrontendFeature(ApiClientOptions options) : IFrontendFeature
{
    public void RegisterServices(IServiceCollection services)
    {
        services.RemoveAll<ICurrentUserContext>();
        services.AddScoped<AuthenticatedCurrentUserContext>();
        services.AddScoped<ICurrentUserContext>(provider =>
            provider.GetRequiredService<AuthenticatedCurrentUserContext>());

        services.TryAddScoped<IAuthSessionService, AuthSessionService>();
        services.TryAddScoped<IAuthApi>(provider => options.UseMocks
            ? new FakeAuthApi()
            : new AuthApi(provider.GetRequiredService<HttpResponseReader>()));
    }
}
