namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;

public sealed record ImpersonatedStudentProfileResponse(
    Guid SessionId,
    Guid ActorId,
    Guid SubjectId,
    Guid StudentId,
    string FullName,
    string Email,
    bool IsReadOnlyImpersonation);
