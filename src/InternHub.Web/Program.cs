using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using InternHub.Web;
using InternHub.Web.Features;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using Microsoft.Extensions.Logging;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiClientOptions = ApiClientConfiguration.Resolve(
    builder.Configuration,
    new Uri(builder.HostEnvironment.BaseAddress),
    builder.HostEnvironment.IsDevelopment());
builder.Services.AddFrontendFeatures(
    FrontendFeatureRegistry.Create(
        builder.HostEnvironment.IsDevelopment(),
        apiClientOptions));

var host = builder.Build();
var restoredSession = await host.Services
    .GetRequiredService<IAuthSessionService>()
    .RestoreAsync();
if (!restoredSession.IsSuccess)
{
    host.Services.GetRequiredService<ILoggerFactory>()
        .CreateLogger("Authentication")
        .LogWarning(
            "Authentication session restoration did not complete: {ErrorType}.",
            restoredSession.Error?.Type);
}

await host.RunAsync();
