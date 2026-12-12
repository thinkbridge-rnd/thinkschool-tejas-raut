using System.Diagnostics;
using QuotesApi.Telemetry;

public class QuoteService
{
    private readonly IQuoteRepository _repository;
    private readonly ILogger<QuoteService> _logger;

    public QuoteService(
        IQuoteRepository repository,
        ILogger<QuoteService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<List<Quote>> GetPageAsync(
        int page,
        int size,
        CancellationToken cancellationToken)
    {
        // Custom span: the EF Core SELECT nests under it, so any time spent here
        // outside the query shows up as a gap in the trace.
        using var activity = QuotesTelemetry.Source.StartActivity("GetQuotesPage");
        activity?.SetTag("quote.page", page);
        activity?.SetTag("quote.page_size", size);

        return await _repository.GetPageAsync(page, size, cancellationToken);
    }

    public async Task<(Quote? Quote, IReadOnlyList<DomainError> Errors)> CreateAsync(
        string? author,
        string? text,
        CancellationToken cancellationToken,
        string? ownerKey = null)
    {
        // Custom span: validation + save. EF Core spans for the INSERT nest under it.
        // Tags carry lengths and counts only, never the author, text or owner key.
        using var activity = QuotesTelemetry.Source.StartActivity("CreateQuote");
        activity?.SetTag("quote.author_length", author?.Length ?? 0);
        activity?.SetTag("quote.text_length", text?.Length ?? 0);

        var result = Quote.Create(author, text, ownerKey);

        if (result.Quote is null)
        {
            activity?.SetTag("quote.validation_error_count", result.Errors.Count);
            activity?.SetStatus(ActivityStatusCode.Error, "Quote validation failed.");
            return result;
        }

        await _repository.AddAsync(result.Quote, cancellationToken);
        activity?.SetTag("quote.id", result.Quote.Id);
        _logger.LogInformation("Created quote {QuoteId}", result.Quote.Id);

        return result;
    }

    public Task<Quote?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return _repository.GetByIdAsync(id, cancellationToken);
    }

    public Task<bool> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return _repository.DeleteAsync(id, cancellationToken);
    }
}