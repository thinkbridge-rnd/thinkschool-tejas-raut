using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Services;

namespace QuotesApi.Tests;

public class RefreshTokenTests
{
    [Fact]
    public async Task Refresh_ReusingOldToken_RevokesReplacementToken()
    {
        const string email = "refresh-test@quotes.local";
        const string password = "RefreshTestPassword!";

        // Keep the connection open for the lifetime of the in-memory database.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["Jwt:SigningKey"] =
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        builder.Services.AddDbContext<QuotesDbContext>(
            options => options.UseSqlite(connection));
        builder.Services.AddJwtAuth(builder.Configuration);

        await using var app = builder.Build();
        app.MapAuthEndpoints();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            await db.Database.EnsureCreatedAsync();
            db.Users.Add(new User
            {
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
            });
            await db.SaveChangesAsync();
        }

        await app.StartAsync();

        using var client = new HttpClient
        {
            BaseAddress = new Uri(app.Urls.Single()),
            Timeout = TimeSpan.FromSeconds(10)
        };

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var originalToken = await ReadRefreshTokenAsync(login);

        using var firstRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = originalToken });
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);

        var replacementToken = await ReadRefreshTokenAsync(firstRefresh);
        Assert.NotEqual(originalToken, replacementToken);

        using var reusedOriginal = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = originalToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reusedOriginal.StatusCode);

        using var revokedReplacement = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = replacementToken });
        Assert.Equal(HttpStatusCode.Unauthorized, revokedReplacement.StatusCode);
    }

    private static async Task<string> ReadRefreshTokenAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("refresh_token").GetString()
            ?? throw new InvalidOperationException("Response is missing a refresh token.");
    }
}