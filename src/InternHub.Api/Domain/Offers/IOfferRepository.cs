namespace InternHub.Api.Domain.Offers;

public interface IOfferRepository
{
    [Obsolete("Saves immediately. Use Add and IUnitOfWork.SaveChangesAsync.")]
    bool AddAndSave(Offer offer);

    [Obsolete("Synchronous read. Use GetByIdAsync.")]
    Offer? GetById(Guid id);

    [Obsolete("Synchronous read.")]
    IReadOnlyCollection<Offer> GetAll();

    [Obsolete("Saves immediately. Change the tracked entity and call IUnitOfWork.SaveChangesAsync.")]
    bool UpdateAndSave(Offer offer);

    [Obsolete("Saves immediately. Use Remove and IUnitOfWork.SaveChangesAsync.")]
    bool DeleteAndSave(Guid id);

    Task<Offer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    void Add(Offer offer);

    void Remove(Offer offer);
}
