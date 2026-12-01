namespace InternHub.Api.Features.SupportImpersonation.Domain;

public static class ImpersonationAuditActions
{
    public const string SessionStart = "impersonation.session.start";
    public const string SessionStatus = "impersonation.session.status";
    public const string SessionStop = "impersonation.session.stop";
    public const string SessionExpire = "impersonation.session.expire";
    public const string SessionRevoke = "impersonation.session.revoke";
    public const string SupportReadStudentProfile = "impersonation.read.student_profile";
    public const string SupportReadStudentCandidacies = "impersonation.read.student_candidacies";
    public const string SupportReadStudentCandidacySummary = "impersonation.read.student_candidacy_summary";
    public const string WriteOperationDenied = "impersonation.write.denied";
    public const string OperationDenied = "impersonation.operation.denied";
    public const string HeaderSpoofingDenied = "impersonation.header_spoofing.denied";
    public const string AuthorizationDenied = "impersonation.authorization.denied";
}
