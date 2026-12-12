public sealed class Collection
{
    private const int MaxItems = 50;
    private readonly List<CollectionItem> _items = new();

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int OwnerId { get; private set; }
    public IReadOnlyList<CollectionItem> Items => _items.AsReadOnly();

    private Collection() { } // Used by EF Core.

    public Collection(string name, int ownerId)
    {
        var trimmedName = name?.Trim();

        if (trimmedName is null || trimmedName.Length < 3 || trimmedName.Length > 80)
        {
            throw new ArgumentException(
                "Collection name must be 3–80 characters.", nameof(name));
        }

        Name = trimmedName;
        OwnerId = ownerId;
    }

    public void AddItem(int quoteId,DateTime addedAtUtc)
    {
        if (_items.Any(item => item.QuoteId == quoteId))
        {
            throw new InvalidOperationException("This quote is already in the collection.");
        }

        if (_items.Count >= MaxItems)
        {
            throw new InvalidOperationException("A collection can contain at most 50 quotes.");
        }

        _items.Add(new CollectionItem(quoteId, addedAtUtc));
    }

    public bool RemoveItem(int quoteId)
    {
        if (_items.RemoveAll(item => item.QuoteId == quoteId) == 0)
        {
            throw new InvalidOperationException("This quote is not in the collection.");
        }

        return true;
    }
}