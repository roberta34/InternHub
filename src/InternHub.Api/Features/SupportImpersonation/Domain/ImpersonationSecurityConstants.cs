namespace InternHub.Api.Features.SupportImpersonation.Domain;

public static class ImpersonationSecurityConstants
{
    /// <summary>
    /// Explicit administrative role required to initiate and operate support impersonation sessions.
    /// Existing Identity provisioning only creates "Student" and "Recruiter"; this role must be
    /// provisioned explicitly for authorized administrators (see integration handoff).
    /// </summary>
    public const string AdminRole = "Admin";

    public const string StudentRole = "Student";
    public const string RecruiterRole = "Recruiter";

    public const string AdminPolicyName = "SupportImpersonationAdmin";

    public const string RoleClaimType = "role";
    public const string SubjectClaimType = "sub";
    public const string StudentIdClaimType = "student_id";
    public const string RecruiterIdClaimType = "recruiter_id";

    public static readonly IReadOnlyList<string> NestedImpersonationClaimTypes =
    [
        "impersonation_session_id",
        "impersonated_by",
        "is_impersonating",
        "act"
    ];

    public static readonly IReadOnlyList<string> ForbiddenSpoofingHeaders =
    [
        "X-Actor-Id",
        "X-User-Id",
        "X-Impersonate-User",
        "X-Impersonate-User-Id",
        "X-Impersonation-Actor",
        "X-Impersonation-Subject",
        "X-Act-As",
        "X-On-Behalf-Of"
    ];
}
