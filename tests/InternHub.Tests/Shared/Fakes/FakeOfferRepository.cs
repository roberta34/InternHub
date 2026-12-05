using InternHub.Api.Domain.Offers;

namespace InternHub.Tests.Shared.Fakes;

internal sealed class FakeOfferRepository : IOfferRepository
{
    public List<Offer> Offers { get; } = [];
    public bool AddResult { get; set; } = true;
    public List<Offer> AddedOffers { get; } = [];
    public List<Offer> RemovedOffers { get; } = [];
    public int UpdateCallCount { get; private set; }
    public int DeleteCallCount { get; private set; }
    public int GetByIdCallCount { get; private set; }
    public Exception? UpdateException { get; set; }
    public bool UpdateResult { get; set; } = true;

    public bool AddAndSave(Offer offer)
    {
        if (!AddResult)
        {
            return false;
        }

        AddedOffers.Add(offer);
        Offers.Add(offer);
        return true;
    }

    public Offer? GetById(Guid id)
    {
        GetByIdCallCount++;
        return Offers.SingleOrDefault(offer => offer.Id == id);
    }

    public IReadOnlyCollection<Offer> GetAll() =>
        Offers.ToArray();

    public bool UpdateAndSave(Offer offer)
    {
        UpdateCallCount++;

        if (UpdateException is not null)
        {
            throw UpdateException;
        }

        return UpdateResult && Offers.Any(existing => existing.Id == offer.Id);
    }

    public bool DeleteAndSave(Guid id)
    {
        DeleteCallCount++;
        var offer = GetById(id);
        return offer is not null && Offers.Remove(offer);
    }

    public Task<Offer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        GetByIdCallCount++;
        return Task.FromResult(Offers.SingleOrDefault(offer => offer.Id == id));
    }

    public void Add(Offer offer)
    {
        AddedOffers.Add(offer);
        Offers.Add(offer);
    }

    public void Remove(Offer offer)
    {
        RemovedOffers.Add(offer);
        Offers.Remove(offer);
    }
}
