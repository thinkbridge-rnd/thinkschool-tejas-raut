using FluentAssertions;

namespace Quotes.Tests.Unit;

public class QuoteTests
{
    [Fact]
    public void Create_WithValidAuthorAndText_ReturnsQuoteWithoutErrors()
    {
        // Arrange
        const string author = "Ann";
        const string text = "Hello";
        const string ownerKey = "issuer|subject";

        // Act
        var result = Quote.Create(author, text, ownerKey);

        // Assert
        result.Quote.Should().NotBeNull();
        result.Quote!.Author.Should().Be(author);
        result.Quote.Text.Should().Be(text);
        result.Quote.OwnerKey.Should().Be(ownerKey);
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Create_WithoutOwnerKey_LeavesOwnerKeyNull()
    {
        // Arrange
        const string author = "Ann";
        const string text = "Hello";

        // Act
        var result = Quote.Create(author, text);

        // Assert
        result.Quote.Should().NotBeNull();
        result.Quote!.OwnerKey.Should().BeNull();
        result.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void Create_WithAuthorLengthWithinLimit_ReturnsQuote(int length)
    {
        // Arrange
        var author = new string('a', length);

        // Act
        var result = Quote.Create(author, "text");

        // Assert
        result.Quote.Should().NotBeNull();
        result.Quote!.Author.Should().Be(author);
        result.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Create_WithTextLengthWithinLimit_ReturnsQuote(int length)
    {
        // Arrange
        var text = new string('t', length);

        // Act
        var result = Quote.Create("author", text);

        // Assert
        result.Quote.Should().NotBeNull();
        result.Quote!.Text.Should().Be(text);
        result.Errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithNullOrWhitespaceAuthor_ReturnsAuthorRequiredError(string? author)
    {
        // Arrange
        const string text = "text";

        // Act
        var result = Quote.Create(author, text);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(new DomainError("author", "Author is required."));
    }

    [Theory]
    [InlineData(201)]
    [InlineData(500)]
    public void Create_WithAuthorOverMaxLength_ReturnsAuthorLengthError(int length)
    {
        // Arrange
        var author = new string('a', length);

        // Act
        var result = Quote.Create(author, "text");

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(new DomainError("author", "Author must be 1–200 characters."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithNullOrWhitespaceText_ReturnsTextRequiredError(string? text)
    {
        // Arrange
        const string author = "author";

        // Act
        var result = Quote.Create(author, text);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(new DomainError("text", "Quote text is required."));
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(5000)]
    public void Create_WithTextOverMaxLength_ReturnsTextLengthError(int length)
    {
        // Arrange
        var text = new string('t', length);

        // Act
        var result = Quote.Create("author", text);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(new DomainError("text", "Quote text must be 1–1000 characters."));
    }

    [Fact]
    public void Create_WithInvalidAuthorAndText_ReturnsBothErrorsInOrder()
    {
        // Arrange
        const string author = "";
        const string text = "";

        // Act
        var result = Quote.Create(author, text);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(
            new DomainError("author", "Author is required."),
            new DomainError("text", "Quote text is required."));
    }
}
