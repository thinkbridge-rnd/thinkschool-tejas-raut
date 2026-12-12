using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Services;

namespace Quotes.Tests.Integration;

public sealed class QuotesApiFactory(SqlServerFixture sqlServer)
    : WebApplicationFactory<global::Program>
{
    private static readonly object EnvironmentLock = new();

    // Each factory gets its own database on the shared container, so tests never share data.
    private readonly string _connectionString = sqlServer.CreateDatabaseConnectionString();

    public byte[] SigningKeyBytes { get; } = RandomNumberGenerator.GetBytes(32);
    public Guid EntraTenantId { get; } = Guid.NewGuid();
    public Guid EntraApiClientId { get; } = Guid.NewGuid();
    public string TestUserPassword { get; } = "IntegrationTestPassword!";
    public DateTimeOffset FixedUtcNow { get; init; } =
        new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public string EntraIssuer =>
        $"https://login.microsoftonline.com/{EntraTenantId}/v2.0";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<QuotesDbContext>();
            services.RemoveAll<DbContextOptions<QuotesDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<QuotesDbContext>>();
            services.AddDbContext<QuotesDbContext>(
                options => options.UseSqlServer(_connectionString));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(new FakeClock(FixedUtcNow));
        });
    }

    public new HttpClient CreateClient()
    {
        var environmentSettings = new Dictionary<string, string?>
        {
            ["Jwt__SigningKey"] = Convert.ToBase64String(SigningKeyBytes),
            ["Entra__TenantId"] = EntraTenantId.ToString(),
            ["Entra__ApiClientId"] = EntraApiClientId.ToString(),
            ["TestUser__Password"] = TestUserPassword,
            ["ASPNETCORE_ENVIRONMENT"] = "Development",
            ["DOTNET_ENVIRONMENT"] = "Development"
        };

        lock (EnvironmentLock)
        {
            var previousSettings = environmentSettings.Keys.ToDictionary(
                name => name,
                Environment.GetEnvironmentVariable);

            try
            {
                foreach (var setting in environmentSettings)
                {
                    Environment.SetEnvironmentVariable(setting.Key, setting.Value);
                }

                return base.CreateClient();
            }
            finally
            {
                foreach (var setting in previousSettings)
                {
                    Environment.SetEnvironmentVariable(setting.Key, setting.Value);
                }
            }
        }
    }

    public HttpClient CreateAuthenticatedClient(string? subject = "1")
    {
        var client = CreateClient();
        SetBearerToken(client, subject);
        return client;
    }

    public void SetBearerToken(HttpClient client, string? subject = "1")
    {
        var claims = subject is null
            ? Array.Empty<Claim>()
            : new[] { new Claim(JwtRegisteredClaimNames.Sub, subject) };
        var token = new JwtSecurityToken(
            issuer: "QuotesApi",
            audience: "QuotesApi",
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(SigningKeyBytes),
                SecurityAlgorithms.HmacSha256));

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer", new JwtSecurityTokenHandler().WriteToken(token));
    }

    private sealed class FakeClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
