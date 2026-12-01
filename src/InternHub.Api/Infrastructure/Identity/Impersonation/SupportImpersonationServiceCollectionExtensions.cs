using InternHub.Api.Features.SupportImpersonation.DenyImpersonatedWrite;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;
using InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Features.SupportImpersonation.StartImpersonation;
using InternHub.Api.Features.SupportImpersonation.StopImpersonation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public static class SupportImpersonationServiceCollectionExtensions
{
    public static IServiceCollection AddSupportImpersonation(
        this IServiceCollection services,
        Action<ImpersonationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var optionsBuilder = services.AddOptions<ImpersonationOptions>();
        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(
                ImpersonationSecurityConstants.AdminPolicyName,
                policy => policy
                    .RequireAuthenticatedUser()
                    .AddRequirements(new SupportImpersonationAdminRequirement()));

        services.AddScoped<IAuthorizationHandler, SupportImpersonationAdminAuthorizationHandler>();
        services.TryAddEnumerable(
            ServiceDescriptor.Transient<IStartupFilter, ImpersonationReadOnlyEnforcementStartupFilter>());

        services.TryAddSingleton<IImpersonationActorGuard, ClaimsPrincipalImpersonationActorGuard>();
        services.TryAddSingleton<IImpersonationOperationAuthorizer, AllowlistImpersonationOperationAuthorizer>();
        services.TryAddSingleton<IOpaqueSessionIdGenerator, CryptoOpaqueSessionIdGenerator>();
        services.TryAddSingleton<IImpersonationAuditStore, InMemoryImpersonationAuditStore>();
        services.TryAddSingleton<IImpersonationSessionStore>(provider =>
            new InMemoryImpersonationSessionStore(provider.GetService<IImpersonationAuditStore>()));
        services.TryAddScoped<IImpersonationSubjectDirectory, IdentityImpersonationSubjectDirectory>();

        services.AddScoped<ImpersonationSessionValidator>();
        services.AddScoped<IStartImpersonationHandler, StartImpersonationHandler>();
        services.AddScoped<IGetImpersonationSessionHandler, GetImpersonationSessionHandler>();
        services.AddScoped<IStopImpersonationHandler, StopImpersonationHandler>();
        services.AddScoped<IReadImpersonatedStudentProfileHandler, ReadImpersonatedStudentProfileHandler>();
        services.AddScoped<IReadImpersonatedStudentCandidaciesHandler, ReadImpersonatedStudentCandidaciesHandler>();
        services.AddScoped<IDenyImpersonatedWriteHandler, DenyImpersonatedWriteHandler>();

        return services;
    }

    /// <summary>
    /// Replaces the default in-memory impersonation session and audit stores with EF Core stores
    /// backed by <typeparamref name="TDbContext"/>. Intended for P1 production DbContext integration
    /// and isolated SQLite integration tests.
    /// </summary>
    public static IServiceCollection AddSupportImpersonationEfCorePersistence<TDbContext>(
        this IServiceCollection services)
        where TDbContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services.RemoveAll<IImpersonationSessionStore>();
        services.RemoveAll<IImpersonationAuditStore>();

        services.AddScoped<IImpersonationAuditStore>(provider =>
            new EfCoreImpersonationAuditStore(provider.GetRequiredService<TDbContext>()));
        services.AddScoped<IImpersonationSessionStore>(provider =>
            new EfCoreImpersonationSessionStore(
                provider.GetRequiredService<TDbContext>(),
                provider.GetRequiredService<IImpersonationAuditStore>()));

        return services;
    }
}
