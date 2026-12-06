using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Features;

public interface IFrontendFeature
{
    void RegisterServices(IServiceCollection services);
}
