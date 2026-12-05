using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.GetSkillGapInsights;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Features.InternshipCandidacies.RecruiterAccess;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Infrastructure.AI.Insights;
using InternHub.Api.Infrastructure.Identity.Impersonation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Api.Features.AIInsights;

public sealed class AIInsightsModule : IFeatureModule
{
    public void RegisterServices(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // defaulturile sunt in clasa, configurarea doar le suprascrie
        services.AddOptions<AiInsightsOptions>()
            .BindConfiguration(AiInsightsOptions.SectionName)
            .Validate(
                options => options.IsValid(),
                "AIInsights configuration is invalid; see docs/AIInsights.md for the allowed ranges.")
            .ValidateOnStart();

        services.AddAuthorization(AiInsightsAuthorization.AddReaderPolicy);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IRecruiterAccessGuard, ClaimsPrincipalRecruiterAccessGuard>();
        services.TryAddSingleton<IImpersonationActorGuard, ClaimsPrincipalImpersonationActorGuard>();
        services.TryAddScoped<IInsightsAccessGuard, ClaimsPrincipalInsightsAccessGuard>();
        services.TryAddSingleton<SkillGapInsightsCalculator>();
        services.TryAddSingleton<AiInsightsObservationAggregator>();
        services.TryAddScoped<IAiInsightsSource, EfCoreAiInsightsSource>();
        services.TryAddScoped<IGetSkillGapInsightsHandler, GetSkillGapInsightsHandler>();
    }

    public void MapEndpoints(RouteGroupBuilder group)
    {
        GetSkillGapInsights.Endpoint.Map(group);
    }
}
