namespace InternHub.Api.Features.AIInsights.Calculation;

public sealed record ReportingPeriod(DateTime FromUtc, DateTime ToUtc)
{
    public TimeSpan Length => ToUtc - FromUtc;

    // perioada anterioara are aceeasi lungime si se termina exact unde incepe asta
    public ReportingPeriod Previous() => new(FromUtc - Length, FromUtc);
}
