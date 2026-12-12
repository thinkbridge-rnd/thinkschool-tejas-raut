using Microsoft.EntityFrameworkCore;

public class QuoteRepository : IQuoteRepository
{
    private readonly QuotesDbContext _db;

    public QuoteRepository(QuotesDbContext db)
    {
        _db = db;
    }

    public Task<List<Quote>> GetPageAsync(
        int page, int size, CancellationToken cancellationToken)
    {
        return _db.Quotes
            .OrderBy(quote => quote.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Quote quote, CancellationToken cancellationToken)
    {
            _db.Quotes.Add(quote);
            await _db.SaveChangesAsync(cancellationToken);
    }

    public Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        return _db.Quotes.FirstOrDefaultAsync(
            quote => quote.Id == id,
            cancellationToken);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var quote = await GetByIdAsync(id, cancellationToken);

        if (quote is null)
        {
            return false;
        }

        quote.Delete();
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

}