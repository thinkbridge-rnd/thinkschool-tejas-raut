using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class CollectionEndpointsIntegrationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task ProtectedCollectionRoutes_WithoutToken_ReturnUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var create = await client.PostAsJsonAsync(
            "/collections/",
            new { name = "Integration favorites", ownerId = 1 });
        using var add = await client.PostAsync(
            "/collections/1/items/1",
            content: null);
        using var remove = await client.DeleteAsync(
            "/collections/1/items/1");

        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, add.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, remove.StatusCode);
    }

    [Fact]
    public async Task CreateCollection_ValidRequest_ReturnsCreated()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            "/collections/",
            new { name = "Integration favorites", ownerId = 1 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.Equal(
            "Integration favorites",
            document.RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public async Task CreateCollection_InvalidName_ReturnsBadRequest()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            "/collections/",
            new { name = "ab", ownerId = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AddQuote_ValidRequest_PersistsFakeClockTime()
    {
        using var factory = new QuotesApiFactory(sqlServer);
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
        Assert.Equal(quoteId, item.QuoteId);
        Assert.Equal(factory.FixedUtcNow.UtcDateTime, item.AddedAt);
    }

    [Fact]
    public async Task AddQuote_MissingCollection_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsync(
            "/collections/999/items/1",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AddQuote_MissingQuote_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var collectionId = await IntegrationTestHelpers.CreateCollectionAsync(client);

        using var response = await client.PostAsync(
            $"/collections/{collectionId}/items/999",
            content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AddQuote_DuplicateItem_ReturnsProblemDetails()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var collectionId = await IntegrationTestHelpers.CreateCollectionAsync(client);
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var first = await client.PostAsync(
            $"/collections/{collectionId}/items/{quoteId}",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        using var duplicate = await client.PostAsync(
            $"/collections/{collectionId}/items/{quoteId}",
            content: null);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.Equal(
            "application/problem+json",
            duplicate.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task RemoveQuote_ExistingItem_ReturnsNoContent()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var collectionId = await IntegrationTestHelpers.CreateCollectionAsync(client);
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var add = await client.PostAsync(
            $"/collections/{collectionId}/items/{quoteId}",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, add.StatusCode);

        using var remove = await client.DeleteAsync(
            $"/collections/{collectionId}/items/{quoteId}");
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
    }

    [Fact]
    public async Task RemoveQuote_MissingCollection_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.DeleteAsync(
            "/collections/999/items/1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RemoveQuote_MissingItem_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var collectionId = await IntegrationTestHelpers.CreateCollectionAsync(client);

        using var response = await client.DeleteAsync(
            $"/collections/{collectionId}/items/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
