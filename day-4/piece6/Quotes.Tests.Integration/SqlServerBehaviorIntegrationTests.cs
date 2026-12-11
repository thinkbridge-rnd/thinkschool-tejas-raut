using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

// Behaviour that differs between SQLite and SQL Server. In-memory SQLite could not catch these.
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBehaviorIntegrationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task Login_EmailInDifferentCase_MatchesUnderCaseInsensitiveCollation()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        // SQL_Latin1_General_CP1_CI_AS ignores case; SQLite's BINARY collation does not.
        using var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "TEST@QUOTES.LOCAL", password = factory.TestUserPassword });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Users_EmailsDifferingOnlyByCase_ViolateUniqueIndex()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

        db.Users.Add(new User { Email = "Test@Quotes.Local", PasswordHash = "hash" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task AddQuote_SubMillisecondClockTime_RoundTripsWithoutRounding()
    {
        // datetime2(7) keeps every .NET tick; the legacy datetime type would round to ~3 ms.
        using var factory = new QuotesApiFactory(sqlServer)
        {
            FixedUtcNow = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero)
                .AddTicks(1_234_567)
        };
        using var client = factory.CreateAuthenticatedClient();
        var collectionId = await IntegrationTestHelpers.CreateCollectionAsync(client);
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var response = await client.PostAsync(
            $"/collections/{collectionId}/items/{quoteId}",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var collection = await db.Collections
            .Include(item => item.Items)
            .SingleAsync(item => item.Id == collectionId);
        var item = Assert.Single(collection.Items);
        Assert.Equal(factory.FixedUtcNow.UtcDateTime, item.AddedAt);
    }

    [Fact]
    public async Task Refresh_ConcurrentRequestsWithSameToken_RotatesExactlyOnce()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        var refreshToken = await IntegrationTestHelpers.LoginAndGetRefreshTokenAsync(
            client, factory.TestUserPassword);

        // Real concurrent connections (in-memory SQLite shared one connection, so it never ran
        // these in parallel). Even with READ_COMMITTED_SNAPSHOT on, the conditional UPDATE waits
        // on the row lock and re-checks the latest committed row, so exactly one request wins.
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken })));

        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.All(
                responses.Where(response => response.StatusCode != HttpStatusCode.OK),
                response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }
}
