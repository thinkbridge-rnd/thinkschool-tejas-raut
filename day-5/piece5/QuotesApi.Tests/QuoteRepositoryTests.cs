using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace QuotesApi.Tests;

public class QuoteRepositoryTests
{
    // Delete is a soft delete: the row stays, normal reads hide it, and deleting it again
    // finds nothing. Losing the query filter or switching to a hard delete breaks this.
    [Fact]
    public async Task DeleteAsync_AlreadySoftDeletedQuote_ReturnsFalseAndKeepsRow()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<QuotesDbContext>().UseSqlite(connection).Options;

        int quoteId;
        await using (var db = new QuotesDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            var quote = Quote.Create("Ann", "Hello", "QuotesApi|1").Quote!;
            await new QuoteRepository(db).AddAsync(quote, CancellationToken.None);
            quoteId = quote.Id;
            Assert.True(await new QuoteRepository(db).DeleteAsync(quoteId, CancellationToken.None));
        }

        bool deletedAgain;
        await using (var db = new QuotesDbContext(options))
        {
            deletedAgain = await new QuoteRepository(db).DeleteAsync(quoteId, CancellationToken.None);
        }

        Assert.False(deletedAgain);
        await using var verify = new QuotesDbContext(options);
        var row = await verify.Quotes.IgnoreQueryFilters().SingleAsync(quote => quote.Id == quoteId);
        Assert.True(row.IsDeleted);
        Assert.Equal("Hello", row.Text);
    }
}
