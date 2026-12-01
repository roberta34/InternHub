using System.Globalization;
using InternHub.Api.Features.AIInsights.Calculation;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.AIInsights.GetSkillGapInsights;

public static class ReportingPeriodResolver
{
    private const string DateFormat = "yyyy-MM-dd";

    public static Result<ReportingPeriod> Resolve(
        string? fromDate,
        string? toDate,
        DateOnly todayUtc,
        int defaultPeriodDays,
        int maximumPeriodDays)
    {
        if (!TryParseOptionalDate(fromDate, out var requestedFrom))
        {
            return Result<ReportingPeriod>.Validation("fromDate must use the yyyy-MM-dd format.");
        }

        if (!TryParseOptionalDate(toDate, out var requestedTo))
        {
            return Result<ReportingPeriod>.Validation("toDate must use the yyyy-MM-dd format.");
        }

        // lucram pe numarul zilei ca sa nu aruncam exceptii la scaderi langa 0001-01-01
        var toDayNumber = (requestedTo ?? todayUtc).DayNumber;
        var fromDayNumber = requestedFrom?.DayNumber ?? toDayNumber - defaultPeriodDays;

        if (toDayNumber > todayUtc.DayNumber)
        {
            return Result<ReportingPeriod>.Validation("toDate must not be after the current UTC date.");
        }

        if (fromDayNumber >= toDayNumber)
        {
            return Result<ReportingPeriod>.Validation("fromDate must be earlier than toDate.");
        }

        var periodDays = toDayNumber - fromDayNumber;

        if (periodDays > maximumPeriodDays)
        {
            return Result<ReportingPeriod>.Validation(
                $"The period must not be longer than {maximumPeriodDays} days.");
        }

        if (fromDayNumber - periodDays < DateOnly.MinValue.DayNumber)
        {
            return Result<ReportingPeriod>.Validation(
                "The period is too early to be compared with a previous period.");
        }

        return Result<ReportingPeriod>.Success(new ReportingPeriod(
            StartOfDayUtc(fromDayNumber),
            StartOfDayUtc(toDayNumber)));
    }

    private static bool TryParseOptionalDate(string? value, out DateOnly? date)
    {
        date = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!DateOnly.TryParseExact(
                value.Trim(),
                DateFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            return false;
        }

        date = parsed;
        return true;
    }

    private static DateTime StartOfDayUtc(int dayNumber) =>
        DateOnly.FromDayNumber(dayNumber).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}
