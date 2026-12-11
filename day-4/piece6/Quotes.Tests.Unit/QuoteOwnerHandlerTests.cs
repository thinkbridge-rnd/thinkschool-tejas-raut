using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;

namespace Quotes.Tests.Unit;

public class QuoteOwnerHandlerTests
{
    // A quote created without an owner has OwnerKey == null, and a caller without iss/sub
    // also has a null owner key. null == null must never count as ownership.
    [Fact]
    public async Task HandleAsync_UserWithoutOwnerKey_DoesNotOwnOwnerlessQuote()
    {
        // Arrange
        var ownerlessQuote = Quote.Create("Ann", "Hello").Quote!;
        var userWithoutKey = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim("iss", "QuotesApi") }, authenticationType: "Test"));
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext(
            new[] { requirement }, userWithoutKey, ownerlessQuote);

        // Act
        await new QuoteOwnerHandler().HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }
}
