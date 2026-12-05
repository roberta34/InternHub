namespace InternHub.Web.Shell.Navigation;

public sealed class DevelopmentRouteCatalog : IDevelopmentRouteCatalog
{
    public bool TryGetRoute(string route, out NavigationItem? item) =>
        NavigationDefinitions.TryGetKnownFeatureRoute(route, out item);
}
