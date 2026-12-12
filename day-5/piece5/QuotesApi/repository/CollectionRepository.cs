using Microsoft.EntityFrameworkCore;

public class CollectionRepository : ICollectionRepository
{
    private readonly QuotesDbContext _db;

    public CollectionRepository(QuotesDbContext db)
    {
        _db = db;
    }

    public Task<Collection?> GetById(int id, CancellationToken cancellationToken)
    {
        return _db.Collections
            .AsTracking()
            .SingleOrDefaultAsync(collection => collection.Id == id, cancellationToken);
    }

    public async Task Add(Collection collection, CancellationToken cancellationToken)
    {
        _db.Collections.Add(collection);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task Update(Collection collection, CancellationToken cancellationToken)
    {
        return _db.SaveChangesAsync(cancellationToken);
    }
}