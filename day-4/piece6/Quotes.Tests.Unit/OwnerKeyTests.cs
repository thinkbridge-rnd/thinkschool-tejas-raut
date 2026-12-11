using System.Security.Claims;
using FluentAssertions;

namespace Quotes.Tests.Unit;

// The owner key decides who may delete a quote, so it must identify one user of one issuer.
public class OwnerKeyTests
{
    [Theory]
    [InlineData(null, "1")]          // No issuer: "|1" would match user "1" of any issuer.
    [InlineData("QuotesApi", null)]  // No subject: "QuotesApi|" would be shared by every such caller.
    public void GetOwnerKey_MissingIssuerOrSubject_ReturnsNull(string? issuer, string? subject)
    {
        // Arrange
        var user = CreateUser(issuer, subject);

        // Act
        var ownerKey = QuoteEndpoints.GetOwnerKey(user);

        // Assert
        ownerKey.Should().BeNull();
    }

    [Fact]
    public void GetOwnerKey_SameSubjectFromDifferentIssuers_ReturnsDifferentKeys()
    {
        // Arrange
        var internalUser = CreateUser("QuotesApi", "1");
        var entraUser = CreateUser("https://login.microsoftonline.com/tenant/v2.0", "1");

        // Act
        var internalKey = QuoteEndpoints.GetOwnerKey(internalUser);
        var entraKey = QuoteEndpoints.GetOwnerKey(entraUser);

        // Assert
        internalKey.Should().Be("QuotesApi|1");
        entraKey.Should().Be("https://login.microsoftonline.com/tenant/v2.0|1");
    }

    private static ClaimsPrincipal CreateUser(string? issuer, string? subject)
    {
        var claims = new List<Claim>();
        if (issuer is not null) claims.Add(new Claim("iss", issuer));
        if (subject is not null) claims.Add(new Claim("sub", subject));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }
}
