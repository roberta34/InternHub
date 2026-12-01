namespace InternHub.Api.Features.SupportImpersonation.Domain;

public enum SupportImpersonationOperation
{
    ViewStudentProfile = 0,
    ViewStudentCandidacies = 1,
    ViewStudentCandidacySummary = 2,
    UpdateOffer = 100,
    DecideCandidacy = 101,
    UpdateStudent = 102,
    DeleteStudent = 103,
    CreateCandidacy = 104,
    WithdrawCandidacy = 105,
    ChangeRolesOrPermissions = 106,
    PasswordOperation = 107,
    AiOperation = 108
}
