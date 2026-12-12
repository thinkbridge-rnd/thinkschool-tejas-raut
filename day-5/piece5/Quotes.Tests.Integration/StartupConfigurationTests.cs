using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Quotes.Tests.Integration;

[Collection(SqlServerCollection.Name)]
public sealed class StartupConfigurationTests(SqlServerFixture sqlServer)
{
    [Fact]
    public async Task CreateClient_UsesTestJwtAndEntraConfigurationInRealProgram()
    {
        using var factory = new QuotesApiFactory(sqlServer);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            "/api/quotes",
            new { author = "Integration author", text = "Signed with test key" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        Assert.Equal(
            factory.EntraTenantId.ToString(),
            configuration["Entra:TenantId"]);
        Assert.Equal(
            factory.EntraApiClientId.ToString(),
            configuration["Entra:ApiClientId"]);

        var signingKey = factory.Services.GetRequiredService<SymmetricSecurityKey>();
        Assert.Equal(factory.SigningKeyBytes, signingKey.Key);

        var entraOptions = factory.Services
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get("Entra");
        Assert.Equal(factory.EntraIssuer, entraOptions.Authority);
    }
}
