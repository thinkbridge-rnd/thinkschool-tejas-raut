using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace QuotesApi.Tests;

public class QuoteAuthorizationTests
{
    [Fact]
    public async Task CreateQuote_WithoutSubject_ReturnsForbidden()
    {
        await WithApiAsync(async (client, signingKey, _, _, _) =>
        {
            SetBearerToken(client, signingKey, subject: null);

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Test quote" });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        });
    }

    [Fact]
    public async Task DeleteQuote_AsDifferentUser_ReturnsForbidden()
    {
        await WithApiAsync(async (client, signingKey, _, _, _) =>
        {
            SetBearerToken(client, signingKey, subject: "1");

            using var created = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Owned quote" });

            Assert.Equal(HttpStatusCode.OK, created.StatusCode);

            using var quote = JsonDocument.Parse(
                await created.Content.ReadAsStringAsync());

            var quoteId = quote.RootElement.GetProperty("id").GetInt32();

            SetBearerToken(client, signingKey, subject: "2");

            using var forbidden = await client.DeleteAsync($"/api/quotes/{quoteId}");

            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

            SetBearerToken(client, signingKey, subject: "1");

            using var deleted = await client.DeleteAsync($"/api/quotes/{quoteId}");

            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        });
    }

    [Fact]
    public async Task AnonymousWriteRequests_ReturnUnauthorized()
    {
        await WithApiAsync(async (client, _, _, _, _) =>
        {
            using var createQuote = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Test quote" });
            Assert.Equal(HttpStatusCode.Unauthorized, createQuote.StatusCode);

            using var deleteQuote = await client.DeleteAsync("/api/quotes/1");
            Assert.Equal(HttpStatusCode.Unauthorized, deleteQuote.StatusCode);

            using var createCollection = await client.PostAsJsonAsync(
                "/collections/", new { name = "My Quotes", ownerId = 1 });
            Assert.Equal(HttpStatusCode.Unauthorized, createCollection.StatusCode);

            using var addQuote = await client.PostAsync(
                "/collections/1/items/1", content: null);
            Assert.Equal(HttpStatusCode.Unauthorized, addQuote.StatusCode);

            using var removeQuote = await client.DeleteAsync(
                "/collections/1/items/1");
            Assert.Equal(HttpStatusCode.Unauthorized, removeQuote.StatusCode);
        });
    }

    [Fact]
    public async Task CreateQuote_WithExpiredAccessToken_ReturnsUnauthorized()
    {
        await WithApiAsync(async (client, signingKey, _, _, _) =>
        {
            SetBearerToken(
                client,
                signingKey,
                subject: "1",
                expiresAt: DateTime.UtcNow.AddMinutes(-1));

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Test quote" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        });
    }

    [Fact]
    public async Task CreateQuote_WithEntraAccessToken_ReturnsOk()
    {
        await WithApiAsync(async (client, _, tenantId, apiClientId, entraSigningKey) =>
        {
            SetEntraBearerToken(client, entraSigningKey, tenantId, apiClientId);

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "SPA user", text = "Entra quote" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    // Selecting the scheme reads the bearer token before validation. Junk tokens must still
    // reach the internal scheme and fail with 401, not crash the selector with a 500.
    [Theory]
    [InlineData("not-a-jwt")]       // CanReadToken is false.
    [InlineData("aaaa.bbbb.cccc")]  // Looks like a JWT, but the header is not JSON.
    public async Task CreateQuote_MalformedBearerToken_ReturnsUnauthorized(string token)
    {
        await WithApiAsync(async (client, _, _, _, _) =>
        {
            client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Test quote" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        });
    }

    // Each case breaks one internal-token validation rule: the signing key or the audience.
    [Theory]
    [InlineData(true, "QuotesApi")]     // Valid claims, signed with a key the API does not trust.
    [InlineData(false, "SomeOtherApi")] // Correct key, but issued for another API.
    public async Task CreateQuote_TamperedInternalToken_ReturnsUnauthorized(
        bool useUnknownKey, string audience)
    {
        await WithApiAsync(async (client, signingKey, _, _, _) =>
        {
            SetBearerToken(
                client,
                useUnknownKey
                    ? new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32))
                    : signingKey,
                subject: "1",
                audience: audience);

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "Test author", text = "Test quote" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        });
    }

    // A token from the right Entra tenant, but issued for another scope or app.
    [Fact]
    public async Task CreateQuote_EntraTokenWithoutApiScope_ReturnsForbidden()
    {
        await WithApiAsync(async (client, _, tenantId, apiClientId, entraSigningKey) =>
        {
            SetEntraBearerToken(client, entraSigningKey, tenantId, apiClientId,
                new Claim(JwtRegisteredClaimNames.Sub, "entra-user"),
                new Claim("scp", "User.Read"));

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "SPA user", text = "Entra quote" });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        });
    }

    // A token with the Entra issuer is routed to the Entra scheme, which must check its signature.
    [Fact]
    public async Task CreateQuote_EntraTokenSignedWithUnknownKey_ReturnsUnauthorized()
    {
        await WithApiAsync(async (client, internalKey, tenantId, apiClientId, _) =>
        {
            SetEntraBearerToken(client, internalKey, tenantId, apiClientId);

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "SPA user", text = "Entra quote" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        });
    }

    // The can-create-quotes policy accepts a valid NameIdentifier when "sub" is blank, but
    // GetOwnerKey reads the blank "sub". The endpoint must refuse rather than save a quote
    // with no owner, which nobody could ever delete.
    [Fact]
    public async Task CreateQuote_EntraTokenWithBlankSubject_ReturnsForbidden()
    {
        await WithApiAsync(async (client, _, tenantId, apiClientId, entraSigningKey) =>
        {
            SetEntraBearerToken(client, entraSigningKey, tenantId, apiClientId,
                new Claim(JwtRegisteredClaimNames.Sub, " "),
                new Claim(ClaimTypes.NameIdentifier, "entra-user"),
                new Claim("scp", "access_as_user"));

            using var response = await client.PostAsJsonAsync(
                "/api/quotes", new { author = "SPA user", text = "Entra quote" });

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        });
    }

    // The quote exists when the endpoint checks ownership, but another request deletes it
    // before this one does. The response must say it was not found, not report success.
    [Fact]
    public async Task DeleteQuote_DeletedByConcurrentRequest_ReturnsNotFound()
    {
        var repository = new ConcurrentDeleteQuoteRepository(
            Quote.Create("Test author", "Owned quote", ownerKey: "QuotesApi|1").Quote!);

        await WithApiAsync(async (client, signingKey, _, _, _) =>
        {
            SetBearerToken(client, signingKey, subject: "1");

            using var response = await client.DeleteAsync("/api/quotes/1");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.True(repository.DeleteAttempted);
        },
        services =>
        {
            services.RemoveAll<IQuoteRepository>();
            services.AddSingleton<IQuoteRepository>(repository);
        });
    }

    private sealed class ConcurrentDeleteQuoteRepository(Quote quote) : IQuoteRepository
    {
        public bool DeleteAttempted { get; private set; }

        public Task<Quote?> GetByIdAsync(int id, CancellationToken cancellationToken)
            => Task.FromResult<Quote?>(quote);

        public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
        {
            DeleteAttempted = true;
            return Task.FromResult(false);
        }

        public Task<List<Quote>> GetPageAsync(int page, int size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AddAsync(Quote quote, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static async Task WithApiAsync(
        Func<HttpClient, SymmetricSecurityKey, Guid, Guid, SymmetricSecurityKey, Task> test,
        Action<IServiceCollection>? configureServices = null)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var keyBytes = RandomNumberGenerator.GetBytes(32);
        var signingKey = new SymmetricSecurityKey(keyBytes);
        var entraSigningKey = new SymmetricSecurityKey(
            RandomNumberGenerator.GetBytes(32))
        {
            KeyId = "test-entra-signing-key"
        };
        var tenantId = Guid.NewGuid();
        var apiClientId = Guid.NewGuid();
        var entraIssuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        var entraConfiguration = new OpenIdConnectConfiguration
        {
            Issuer = entraIssuer
        };
        entraConfiguration.SigningKeys.Add(entraSigningKey);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Configuration["Jwt:SigningKey"] = Convert.ToBase64String(keyBytes);
        builder.Configuration["Entra:TenantId"] = tenantId.ToString();
        builder.Configuration["Entra:ApiClientId"] = apiClientId.ToString();

        builder.Services.AddInfrastructure();
        builder.Services.RemoveAll<DbContextOptions<QuotesDbContext>>();
        builder.Services.RemoveAll<IDbContextOptionsConfiguration<QuotesDbContext>>();
        builder.Services.AddDbContext<QuotesDbContext>(
            options => options.UseSqlite(connection));
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddJwtAuth(builder.Configuration);
        builder.Services.PostConfigure<JwtBearerOptions>("Entra", options =>
        {
            options.Authority = null;
            options.ConfigurationManager =
                new StaticConfigurationManager<OpenIdConnectConfiguration>(
                    entraConfiguration);
        });
        configureServices?.Invoke(builder.Services);

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapQuoteEndpoints();
        app.MapCollectionEndpoints();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            await db.Database.EnsureCreatedAsync();
        }

        await app.StartAsync();

        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single()),
            Timeout = TimeSpan.FromSeconds(10)
        };

        await test(client, signingKey, tenantId, apiClientId, entraSigningKey);
    }

    private static void SetBearerToken(
        HttpClient client,
        SymmetricSecurityKey signingKey,
        string? subject,
        DateTime? expiresAt = null,
        string audience = "QuotesApi")
    {
        var claims = new List<Claim>();

        if (subject is not null)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, subject));
        }

        var token = new JwtSecurityToken(
            issuer: "QuotesApi",
            audience: audience,
            claims: claims,
            expires: expiresAt ?? DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                signingKey, SecurityAlgorithms.HmacSha256));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }

    private static void SetEntraBearerToken(
        HttpClient client,
        SymmetricSecurityKey signingKey,
        Guid tenantId,
        Guid apiClientId,
        params Claim[] claims)
    {
        var issuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: apiClientId.ToString(),
            claims: claims.Length > 0
                ? claims
                : new[]
                {
                    new Claim(JwtRegisteredClaimNames.Sub, "entra-user"),
                    new Claim("scp", "access_as_user")
                },
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                signingKey, SecurityAlgorithms.HmacSha256));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }
}