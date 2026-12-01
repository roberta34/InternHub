namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class ImpersonationReadOnlyEnforcementStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.UseSupportImpersonationReadOnlyEnforcement();
            next(app);
        };
}

public static class SupportImpersonationApplicationBuilderExtensions
{
    public static IApplicationBuilder UseSupportImpersonationReadOnlyEnforcement(
        this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.UseMiddleware<ImpersonationReadOnlyEnforcementMiddleware>();
    }
}
