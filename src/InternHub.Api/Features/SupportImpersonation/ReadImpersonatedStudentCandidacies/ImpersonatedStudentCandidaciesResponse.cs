using InternHub.Api.Domain.InternshipCandidacies;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;

public sealed record ImpersonatedStudentCandidacyItem(
    Guid CandidacyId,
    Guid OfferId,
    string OfferTitle,
    string CompanyName,
    DateTime ApplicationDate,
    InternshipCandidacyStatus Status);

public sealed record ImpersonatedStudentCandidaciesResponse(
    Guid SessionId,
    Guid ActorId,
    Guid SubjectId,
    Guid StudentId,
    bool IsReadOnlyImpersonation,
    IReadOnlyList<ImpersonatedStudentCandidacyItem> Candidacies);
