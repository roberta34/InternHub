using InternHub.Web.Shell.Api;

namespace InternHub.Web.Features;

public static class FrontendFeatureRegistry
{
    public static IReadOnlyList<IFrontendFeature> Create(
        bool includeDevelopmentRoutes,
        ApiClientOptions? apiClientOptions = null)
    {
        var features = new List<IFrontendFeature>
        {
            new ShellFrontendFeature(includeDevelopmentRoutes)
        };

        if (apiClientOptions is not null)
        {
            features.Add(new ApiFrontendFeature(apiClientOptions));
            features.Add(new AuthFrontendFeature(apiClientOptions));
        }

        return features;
    }
}
