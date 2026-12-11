using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class AuthEndpointsIntegrationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task Login_ValidSeededUser_ReturnsAccessAndRefreshTokens()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await LoginAsync(client, factory.TestUserPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(
            document.RootElement.GetProperty("access_token").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(
            document.RootElement.GetProperty("refresh_token").GetString()));
    }

    [Fact]
    public async Task Login_InvalidCredentials_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await LoginAsync(client, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_ValidToken_RotatesRefreshToken()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        var originalToken = await LoginAndGetRefreshTokenAsync(
            client, factory.TestUserPassword);

        using var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new { refreshToken = originalToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());
        var replacement = document.RootElement
            .GetProperty("refresh_token")
            .GetString();
        Assert.False(string.IsNullOrWhiteSpace(replacement));
        Assert.NotEqual(originalToken, replacement);
    }

    [Fact]
    public async Task Refresh_InvalidToken_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new { refreshToken = "not-a-refresh-token" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ValidToken_RevokesRefreshToken()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        var refreshToken = await LoginAndGetRefreshTokenAsync(
            client, factory.TestUserPassword);

        using var logout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new { refreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var refresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Logout_InvalidToken_ReturnsBadRequest()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new { refreshToken = "not-a-refresh-token" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Each case reaches a different rejection: a missing email (would throw at Trim), a missing
    // password (would throw in BCrypt), and an unknown email (no user to verify against).
    [Theory]
    [InlineData(null, true)]
    [InlineData("test@quotes.local", false)]
    [InlineData("unknown@quotes.local", true)]
    public async Task Login_MissingOrUnknownCredentials_ReturnsUnauthorized(
        string? email, bool sendCorrectPassword)
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = sendCorrectPassword ? factory.TestUserPassword : null });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // BCrypt only uses the first 72 bytes of a password. "é" is 2 bytes in UTF-8, so 36 of them
    // fill the limit exactly and 37 (74 bytes, but only 37 characters) must be rejected; otherwise
    // the extra character is ignored and a different password logs in.
    [Fact]
    public async Task Login_PasswordOver72Utf8Bytes_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        var password = new string('é', 36);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            db.Users.Add(new User
            {
                Email = "long-password@quotes.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
            });
            await db.SaveChangesAsync();
        }

        using var exact = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "long-password@quotes.local", password });
        using var tooLong = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "long-password@quotes.local", password = password + "é" });

        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, tooLong.StatusCode);
    }

    // The tokens are only useful if the API accepts them. A quote created with the login token
    // is deleted with the refreshed token, so both must carry the same user as owner.
    [Fact]
    public async Task LoginAndRefresh_IssuedAccessTokens_AuthorizeTheSameUser()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();

        using var login = await LoginAsync(client, factory.TestUserPassword);
        var (loginAccessToken, refreshToken) = await ReadTokensAsync(login);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", loginAccessToken);
        var quoteId = await IntegrationTestHelpers.CreateQuoteAsync(client);

        client.DefaultRequestHeaders.Authorization = null;
        using var refresh = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        var (refreshedAccessToken, _) = await ReadTokensAsync(refresh);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", refreshedAccessToken);
        using var delete = await client.DeleteAsync($"/api/quotes/{quoteId}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task Refresh_ExpiredToken_ReturnsUnauthorized()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateClient();
        var refreshToken = await LoginAndGetRefreshTokenAsync(client, factory.TestUserPassword);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            var expired = await db.RefreshTokens.ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
            Assert.Equal(1, expired);
        }

        using var response = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<(string AccessToken, string RefreshToken)> ReadTokensAsync(
        HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (
            document.RootElement.GetProperty("access_token").GetString()!,
            document.RootElement.GetProperty("refresh_token").GetString()!);
    }

    private static Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string password)
    {
        return client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "test@quotes.local", password });
    }

    private static async Task<string> LoginAndGetRefreshTokenAsync(
        HttpClient client,
        string password)
    {
        using var login = await LoginAsync(client, password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var document = JsonDocument.Parse(
            await login.Content.ReadAsStringAsync());
        return document.RootElement
            .GetProperty("refresh_token")
            .GetString()
            ?? throw new InvalidOperationException(
                "Login response did not contain a refresh token.");
    }
}
