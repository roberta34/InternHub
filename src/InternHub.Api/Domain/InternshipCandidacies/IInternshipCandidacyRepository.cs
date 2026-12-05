namespace InternHub.Api.Domain.InternshipCandidacies;

public interface IInternshipCandidacyRepository
{
    [Obsolete("Saves immediately. Use Add and IUnitOfWork.SaveChangesAsync.")]
    bool AddAndSave(InternshipCandidacy candidacy);

    [Obsolete("Synchronous read. Use GetByIdAsync.")]
    InternshipCandidacy? GetById(Guid id);

    [Obsolete("Synchronous read.")]
    IReadOnlyList<InternshipCandidacy> GetByStudent(Guid studentId);

    [Obsolete("Synchronous read.")]
    IReadOnlyList<InternshipCandidacy> GetByOffer(Guid offerId);

    [Obsolete("Synchronous read.")]
    bool HasActiveForStudentAndOffer(Guid studentId, Guid offerId);

    [Obsolete("Synchronous read.")]
    int CountActiveForStudent(Guid studentId);

    [Obsolete("Synchronous read. Use CountAcceptedForOfferAsync.")]
    int CountAcceptedForOffer(Guid offerId);

    [Obsolete("Saves immediately. Change the tracked entity and call IUnitOfWork.SaveChangesAsync.")]
    bool UpdateAndSave(InternshipCandidacy candidacy);

    Task<InternshipCandidacy?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(InternshipCandidacy candidacy);

    Task<bool> ExistsForStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    Task<bool> ExistsForOfferAsync(Guid offerId, CancellationToken cancellationToken = default);

    Task<int> CountAcceptedForOfferAsync(Guid offerId, CancellationToken cancellationToken = default);
}
