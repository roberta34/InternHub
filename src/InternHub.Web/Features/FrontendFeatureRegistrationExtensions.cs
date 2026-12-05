using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Features;

public static class FrontendFeatureRegistrationExtensions
{
    public static IServiceCollection AddFrontendFeatures(
        this IServiceCollection services,
        IEnumerable<IFrontendFeature> features)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(features);

        foreach (var feature in features)
        {
            ArgumentNullException.ThrowIfNull(feature);
            feature.RegisterServices(services);
        }

        return services;
    }
}
