using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.AIInsights.Sources;
using InternHub.Api.Features.Shared;
using Microsoft.Extensions.Options;

namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public sealed class GetSkillGapInsightsHandler(
    IInsightsAccessGuard insightsAccessGuard,
    IAiInsightsSource insightsSource,
    SkillGapInsightsCalculator calculator,
    IOptions<AiInsightsOptions> options,
    TimeProvider timeProvider) : IGetSkillGapInsightsHandler
{
    public async Task<Result<GetSkillGapInsightsResponse>> HandleAsync(
        GetSkillGapInsightsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var access = await insightsAccessGuard.ResolveAsync(
            query.User,
            cancellationToken);

        if (access == ResultStatus.Unauthorized)
        {
            return Result<GetSkillGapInsightsResponse>.Unauthorized("Authentication is required.");
        }

        if (access != ResultStatus.Success)
        {
            return Result<GetSkillGapInsightsResponse>.Forbidden(
                "A valid recruiter or administrator identity is required.");
        }

        var insightsOptions = options.Value;
        var todayUtc = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var periodResult = ReportingPeriodResolver.Resolve(
            query.FromDate,
            query.ToDate,
            todayUtc,
            insightsOptions.DefaultPeriodDays,
            insightsOptions.MaximumPeriodDays);

        if (periodResult.Status != ResultStatus.Success || periodResult.Value is null)
        {
            return Result<GetSkillGapInsightsResponse>.Validation(
                periodResult.Error ?? "The requested period is invalid.");
        }

        var period = periodResult.Value;
        var previousPeriod = period.Previous();
        var settings = insightsOptions.ToSettings();

        var current = await insightsSource.LoadAggregatesAsync(
            period.FromUtc,
            period.ToUtc,
            cancellationToken);

        // daca perioada curenta nu are cohorta, nu mai citim nimic din cea trecuta
        AiAggregateSnapshot? previous = null;

        if (calculator.HasSufficientCohort(current, settings))
        {
            previous = await insightsSource.LoadAggregatesAsync(
                previousPeriod.FromUtc,
                previousPeriod.ToUtc,
                cancellationToken);
        }

        var report = calculator.Calculate(current, previous, settings);

        return Result<GetSkillGapInsightsResponse>.Success(
            ToResponse(report, period, previousPeriod, settings.MinimumCohortSize));
    }

    private static GetSkillGapInsightsResponse ToResponse(
        SkillGapInsightsReport report,
        ReportingPeriod period,
        ReportingPeriod previousPeriod,
        int minimumCohortSize) =>
        new(
            report.Availability.ToString(),
            period.FromUtc,
            period.ToUtc,
            previousPeriod.FromUtc,
            previousPeriod.ToUtc,
            minimumCohortSize,
            report.EligibleEvaluations,
            report.DistinctContributors,
            report.PreviousPeriodAvailability?.ToString(),
            report.SuppressedSkillCount,
            report.Skills
                .Select(insight => new SkillGapInsightResponse(
                    insight.Skill,
                    insight.MissingCount,
                    insight.DistinctContributors,
                    insight.Frequency,
                    insight.SmoothedRate,
                    insight.PreviousSmoothedRate,
                    insight.RateChange,
                    insight.Trend.ToString()))
                .ToArray());
}
