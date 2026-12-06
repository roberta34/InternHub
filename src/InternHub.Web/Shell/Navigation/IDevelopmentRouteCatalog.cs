namespace InternHub.Web.Shell.Navigation;

public interface IDevelopmentRouteCatalog
{
    bool TryGetRoute(string route, out NavigationItem? item);
}
