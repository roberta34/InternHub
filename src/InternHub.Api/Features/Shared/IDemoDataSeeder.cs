namespace InternHub.Api.Features.Shared;

public interface IDemoDataSeeder
{
    int Order { get; }
    Task SeedAsync(CancellationToken cancellationToken = default);
}
