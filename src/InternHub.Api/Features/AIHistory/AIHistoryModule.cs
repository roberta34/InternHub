using InternHub.Api.Features.AIHistory.GetMyHistory;
using InternHub.Api.Features.AIHistory.SaveEvaluation;
using InternHub.Api.Features.AIHistory.DeleteMyHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.AI.Fallback;
using InternHub.Api.Infrastructure.AI.History;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InternHub.Api.Features.AIHistory;

public sealed class AIHistoryModule : IFeatureModule
{
    public void RegisterServices(IServiceCollection services)
    {
        services.TryAddScoped<IStudentAccessGuard, ClaimsPrincipalStudentAccessGuard>();
        services.TryAddSingleton<ICvFingerprintService, HmacSha256CvFingerprintService>();
        services.TryAddSingleton<
            IAiEvaluationHistoryRetentionPolicy,
            ConfiguredAiEvaluationHistoryRetentionPolicy>();
        services.AddScoped<IAiEvaluationVersionContext, AiEvaluationVersionContext>();
        services.AddSingleton<IAiEvaluationVersionResolver, AiEvaluationVersionResolver>();
        services.AddScoped<IAiEvaluationHistorySaveAdapter, AiEvaluationHistorySaveAdapter>();
        services.AddScoped<ISaveEvaluationHandler, SaveEvaluationHandler>();
        services.AddScoped<IGetMyHistoryHandler, GetMyHistoryHandler>();
        services.AddScoped<IDeleteMyHistoryHandler, DeleteMyHistoryHandler>();
    }

    public void MapEndpoints(RouteGroupBuilder group)
    {
        GetMyHistory.Endpoint.Map(group);
        DeleteMyHistory.Endpoint.Map(group);
    }
}
