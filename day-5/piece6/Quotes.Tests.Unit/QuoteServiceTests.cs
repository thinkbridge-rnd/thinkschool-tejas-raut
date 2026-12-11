using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Quotes.Tests.Unit;

public class QuoteServiceTests
{
    [Fact]
    public async Task CreateAsync_WithValidInput_SavesAndReturnsQuote()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await service.CreateAsync("Ann", "Hello", cancellation.Token, "issuer|subject");

        // Assert
        result.Quote.Should().NotBeNull();
        result.Quote!.OwnerKey.Should().Be("issuer|subject");
        result.Errors.Should().BeEmpty();
        var calls = repository.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IQuoteRepository.AddAsync)).ToList();
        calls.Should().ContainSingle();
        calls[0].GetArguments().Should().Equal(result.Quote, cancellation.Token);
    }

    [Theory]
    [InlineData(null, "text")]
    [InlineData("author", "")]
    [InlineData("", "")]
    public async Task CreateAsync_WithInvalidInput_DoesNotCallRepository(string? author, string? text)
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);

        // Act
        var result = await service.CreateAsync(author, text, CancellationToken.None);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().NotBeEmpty();
        repository.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_WithInvalidInput_ReturnsValidationErrors()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);

        // Act
        var result = await service.CreateAsync("", "", CancellationToken.None);

        // Assert
        result.Quote.Should().BeNull();
        result.Errors.Should().Equal(
            new DomainError("author", "Author is required."),
            new DomainError("text", "Quote text is required."));
    }

    [Fact]
    public async Task GetPageAsync_WithPageAndSize_ReturnsRepositoryResult()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        var quotes = new List<Quote> { Quote.Create("Ann", "Hello").Quote! };
        using var cancellation = new CancellationTokenSource();
        repository.GetPageAsync(2, 10, cancellation.Token).Returns(quotes);
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);

        // Act
        var result = await service.GetPageAsync(2, 10, cancellation.Token);

        // Assert
        result.Should().BeSameAs(quotes);
        var calls = repository.ReceivedCalls().ToList();
        calls.Should().ContainSingle();
        calls[0].GetMethodInfo().Name.Should().Be(nameof(IQuoteRepository.GetPageAsync));
        calls[0].GetArguments().Should().Equal(2, 10, cancellation.Token);
    }

    [Fact]
    public async Task GetByIdAsync_WhenQuoteMissing_ReturnsNull()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        repository.GetByIdAsync(99, CancellationToken.None).Returns((Quote?)null);
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);

        // Act
        var result = await service.GetByIdAsync(99, CancellationToken.None);

        // Assert
        result.Should().BeNull();
        var calls = repository.ReceivedCalls().ToList();
        calls.Should().ContainSingle();
        calls[0].GetArguments().Should().Equal(99, CancellationToken.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_WhenRepositoryReturns_ReturnsSameResult(bool deleted)
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        repository.DeleteAsync(7, CancellationToken.None).Returns(deleted);
        var service = new QuoteService(repository, NullLogger<QuoteService>.Instance);

        // Act
        var result = await service.DeleteAsync(7, CancellationToken.None);

        // Assert
        result.Should().Be(deleted);
        var calls = repository.ReceivedCalls().ToList();
        calls.Should().ContainSingle();
        calls[0].GetArguments().Should().Equal(7, CancellationToken.None);
    }
}
