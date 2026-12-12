public interface ICollectionRepository
{
    Task<Collection?> GetById(int id, CancellationToken cancellationToken);
    Task Add(Collection collection, CancellationToken cancellationToken);
    Task Update(Collection collection, CancellationToken cancellationToken);
}