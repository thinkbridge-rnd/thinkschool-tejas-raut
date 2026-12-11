using QuotesApi.Services;

public class CollectionService
{
    private readonly IClock _clock;

    public CollectionService(IClock clock)
    {
        _clock = clock;
    }

    public void AddQuote(Collection collection, int quoteId)
    {
        collection.AddItem(quoteId, _clock.UtcNow.UtcDateTime);
    }
}
