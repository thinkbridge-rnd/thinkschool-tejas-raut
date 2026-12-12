using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class QuoteEndpointsIntegrationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task Root_ReturnsHelloWorld()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Hello World!", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetQuotes_ValidPage_ReturnsQuotes()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var response = await client.GetAsync("/api/quotes?page=1&size=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.Contains(
            document.RootElement.EnumerateArray(),
            quote => quote.GetProperty("id").GetInt32() == quoteId);
    }

    [Theory]
    [InlineData("0", "10")]
    [InlineData("1", "invalid")]
    [InlineData("invalid", "10")]
    [InlineData("2147483647", "2")] // (page - 1) * size overflows int; must not reach SQL as a negative OFFSET.
    public async Task GetQuotes_InvalidPagination_ReturnsProblemDetails(
        string page,
        string size)
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            $"/api/quotes?page={page}&size={size}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task CreateQuote_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Integration author", text = "Unauthorized quote" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateQuote_WithValidToken_ReturnsQuote()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Integration author", text = "Signed with test key" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.Equal(
            "Integration author",
            document.RootElement.GetProperty("author").GetString());
        Assert.Equal(
            "Signed with test key",
            document.RootElement.GetProperty("text").GetString());
        Assert.True(document.RootElement.GetProperty("id").GetInt32() > 0);
    }

    [Fact]
    public async Task CreateQuote_InvalidFields_ReturnsProblemDetails()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = " ", text = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "application/problem+json",
            response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        var errors = document.RootElement.GetProperty("errors");
        Assert.True(errors.TryGetProperty("author", out _));
        Assert.True(errors.TryGetProperty("text", out _));
    }

    [Fact]
    public async Task CreateQuote_AuthenticatedTokenWithoutSubject_ReturnsForbidden()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient(subject: null);

        using var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Integration author", text = "No subject" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetQuoteById_ExistingQuote_ReturnsQuote()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var response = await client.GetAsync($"/api/quotes/{quoteId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.Equal(quoteId, document.RootElement.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task GetQuoteById_MissingQuote_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/quotes/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.DeleteAsync("/api/quotes/1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Existence is checked before ownership: a missing quote is 404 for any signed-in user.
    [Fact]
    public async Task DeleteQuote_MissingQuote_ReturnsNotFound()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.DeleteAsync("/api/quotes/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_DifferentOwner_ReturnsForbidden()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient("owner-1");
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        factory.SetBearerToken(client, "owner-2");
        using var response = await client.DeleteAsync($"/api/quotes/{quoteId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeleteQuote_Owner_SoftDeletesAndReturnsNoContent()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient("owner-1");
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        using var deleteResponse = await client.DeleteAsync(
            $"/api/quotes/{quoteId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        using var getResponse = await client.GetAsync(
            $"/api/quotes/{quoteId}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }
}
