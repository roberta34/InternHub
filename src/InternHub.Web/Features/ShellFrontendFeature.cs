using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Extensions;
using InternHub.Web.Shell.Navigation;
using InternHub.Web.Shell.Support;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Web.Features;

public sealed class ShellFrontendFeature(bool includeDevelopmentRoutes) : IFrontendFeature
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddAuthorizationCore();
        services.TryAddSingleton<ICurrentUserContext, AnonymousCurrentUserContext>();
        services.TryAddSingleton<ISupportNavigationState, InactiveSupportNavigationState>();
        services.TryAddSingleton<IShellExtensionSlots, EmptyShellExtensionSlots>();
        services.TryAddScoped<ToastService>();
        services.TryAddScoped<CurrentUserAuthenticationStateProvider>();
        services.TryAddScoped<AuthenticationStateProvider>(serviceProvider =>
            serviceProvider.GetRequiredService<CurrentUserAuthenticationStateProvider>());

        if (includeDevelopmentRoutes)
        {
            services.TryAddSingleton<IDevelopmentRouteCatalog, DevelopmentRouteCatalog>();
        }
    }
}
