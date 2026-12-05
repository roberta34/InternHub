using InternHub.Api.Features.Shared;

namespace InternHub.Api.Infrastructure.Persistence.DemoData;

internal static class DemoDataSeeding
{
    public static async Task SeedAsync(
        IServiceProvider services,
        IConfiguration configuration,
        IHostEnvironment environment,
        CancellationToken cancellationToken = default)
    {
        if (!environment.IsDevelopment() || !configuration.GetValue<bool>("Seed:DemoData"))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        foreach (var seeder in scope.ServiceProvider.GetServices<IDemoDataSeeder>().OrderBy(seeder => seeder.Order))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await seeder.SeedAsync(cancellationToken);
        }
    }
}
