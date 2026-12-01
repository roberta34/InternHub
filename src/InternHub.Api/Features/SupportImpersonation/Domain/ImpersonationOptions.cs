namespace InternHub.Api.Features.SupportImpersonation.Domain;

public sealed class ImpersonationOptions
{
    public const string SectionName = "SupportImpersonation";

    public TimeSpan DefaultSessionDuration { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan MaxSessionDuration { get; set; } = TimeSpan.FromMinutes(60);

    public int MinReasonLength { get; set; } = 5;

    public int MaxReasonLength { get; set; } = 500;

    /// <summary>
    /// Administrators cannot impersonate other administrators unless explicitly enabled by security policy.
    /// </summary>
    public bool AllowAdminToAdminImpersonation { get; set; }
}
