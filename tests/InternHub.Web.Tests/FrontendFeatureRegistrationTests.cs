using FluentAssertions;
using InternHub.Web.Features;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Tests;

public class FrontendFeatureRegistrationTests
{
    [Fact]
    public void Given_ExplicitFeature_When_Registered_Then_FeatureOwnsItsServices()
    {
        var services = new ServiceCollection();

        services.AddFrontendFeatures([new ExampleFrontendFeature()]);

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ExampleFeatureService>().Should().NotBeNull();
    }

    [Fact]
    public void Given_DevelopmentRegistry_When_Registered_Then_KnownRouteCatalogIsAvailable()
    {
        var services = new ServiceCollection();
        services.AddFrontendFeatures(FrontendFeatureRegistry.Create(includeDevelopmentRoutes: true));

        using var provider = services.BuildServiceProvider();

        var catalog = provider.GetRequiredService<IDevelopmentRouteCatalog>();
        catalog.TryGetRoute(AppRoutes.StudentApplications, out var item).Should().BeTrue();
        item!.Route.Should().Be(AppRoutes.StudentApplications);
    }

    [Fact]
    public void Given_ProductionRegistry_When_Registered_Then_DevelopmentCatalogIsAbsent()
    {
        var services = new ServiceCollection();
        services.AddFrontendFeatures(FrontendFeatureRegistry.Create(includeDevelopmentRoutes: false));

        using var provider = services.BuildServiceProvider();

        provider.GetService<IDevelopmentRouteCatalog>().Should().BeNull();
    }

    [Fact]
    public void Given_ShellFeature_When_Registered_Then_ToastServiceIsScoped()
    {
        var services = new ServiceCollection();
        services.AddFrontendFeatures(FrontendFeatureRegistry.Create(includeDevelopmentRoutes: false));
        using var provider = services.BuildServiceProvider();

        var firstScope = provider.CreateScope();
        var secondScope = provider.CreateScope();
        using (firstScope)
        using (secondScope)
        {
            var first = firstScope.ServiceProvider.GetRequiredService<ToastService>();
            var repeated = firstScope.ServiceProvider.GetRequiredService<ToastService>();
            var otherScope = secondScope.ServiceProvider.GetRequiredService<ToastService>();

            repeated.Should().BeSameAs(first);
            otherScope.Should().NotBeSameAs(first);
        }
    }

    [Fact]
    public void Given_DevelopmentMockRegistry_When_Registered_Then_UsesSingleSharedAuthContextAndFakeApi()
    {
        var services = new ServiceCollection();
        services.AddFrontendFeatures(FrontendFeatureRegistry.Create(
            includeDevelopmentRoutes: true,
            new ApiClientOptions(new Uri("https://internhub.test/api/v1/"), UseMocks: true)));
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAuthApi>().Should().BeOfType<FakeAuthApi>();
        provider.GetRequiredService<ICurrentUserContext>()
            .Should().BeOfType<AuthenticatedCurrentUserContext>();
        provider.GetServices<ICurrentUserContext>().Should().ContainSingle();
        provider.GetRequiredService<AuthenticationStateProvider>()
            .Should().BeSameAs(provider.GetRequiredService<CurrentUserAuthenticationStateProvider>());
    }

    [Fact]
    public void Given_ProductionApiRegistry_When_Registered_Then_UsesRealAuthApi()
    {
        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new InMemoryJsRuntime());
        services.AddFrontendFeatures(FrontendFeatureRegistry.Create(
            includeDevelopmentRoutes: false,
            new ApiClientOptions(new Uri("https://internhub.test/api/v1/"), UseMocks: false)));
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAuthApi>().Should().BeOfType<AuthApi>();
    }

    private sealed class ExampleFrontendFeature : IFrontendFeature
    {
        public void RegisterServices(IServiceCollection services)
        {
            services.AddSingleton<ExampleFeatureService>();
        }
    }

    private sealed class ExampleFeatureService;
}
