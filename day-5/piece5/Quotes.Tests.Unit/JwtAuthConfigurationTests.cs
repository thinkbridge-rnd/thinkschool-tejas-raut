using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

// AddJwtAuth must fail at startup on bad configuration. Without these guards a missing or
// short signing key would only fail later, at the first login, or be accepted as a weak key.
public class JwtAuthConfigurationTests
{
    [Theory]
    [InlineData("Jwt:SigningKey", null, "Set Jwt:SigningKey.")]
    [InlineData("Jwt:SigningKey", "AAAAAAAAAAAAAAAAAAAAAA==", "Jwt:SigningKey must decode to 32 bytes.")] // 16 bytes
    [InlineData("Entra:TenantId", null, "Set Entra:TenantId.")]
    [InlineData("Entra:ApiClientId", null, "Set Entra:ApiClientId.")]
    public void AddJwtAuth_InvalidConfiguration_ThrowsWithClearMessage(
        string key, string? value, string expectedMessage)
    {
        // Arrange
        var settings = new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Entra:TenantId"] = Guid.NewGuid().ToString(),
            ["Entra:ApiClientId"] = Guid.NewGuid().ToString()
        };
        settings[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        // Act
        Action act = () => new ServiceCollection().AddJwtAuth(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage(expectedMessage);
    }
}
