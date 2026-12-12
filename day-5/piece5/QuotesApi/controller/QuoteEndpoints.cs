using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
public static class QuoteEndpoints
{
    public static void MapQuoteEndpoints(this WebApplication app)
    {
        app.MapGet("/api/quotes", GetQuotesAsync);
        app.MapPost("/api/quotes", CreateQuoteAsync).RequireAuthorization().RequireAuthorization("can-create-quotes");
        app.MapGet("/api/quotes/{id:int}", GetQuoteByIdAsync);
        app.MapDelete("/api/quotes/{id:int}", DeleteQuoteAsync).RequireAuthorization();
    }

    private static async Task<IResult> GetQuotesAsync(
    string? page,
    string? size,
    QuoteService service,
    CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();

        if (!int.TryParse(page, out var pageNumber) || pageNumber < 1)
        {
            errors["page"] = new[] { "Page must be a positive integer." };
        }

        if (!int.TryParse(size, out var pageSize) || pageSize < 1)
        {
            errors["size"] = new[] { "Size must be a positive integer." };
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if ((long)(pageNumber - 1) * pageSize > int.MaxValue)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["page"] = new[] { "Page is too large for the requested size." }
            });
        }

        var quotes = await service.GetPageAsync(
            pageNumber, pageSize, cancellationToken);

        return Results.Ok(quotes);
    }

    internal static string? GetOwnerKey(ClaimsPrincipal user)
{
    var issuer = user.FindFirst("iss")?.Value;
    var subject = user.FindFirst("sub")?.Value
        ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    if (string.IsNullOrWhiteSpace(issuer) ||
        string.IsNullOrWhiteSpace(subject))
    {
        return null;
    }

    return $"{issuer}|{subject}";
}

    private static async Task<IResult> CreateQuoteAsync(
    CreateQuoteRequest request,
    QuoteService service,
    CancellationToken cancellationToken,
    ClaimsPrincipal user,
    ILoggerFactory loggerFactory)
    {
        loggerFactory.CreateLogger(nameof(QuoteEndpoints)).LogInformation(
            "Create quote request received for author {Author}", request.Author);

        var ownerKey = GetOwnerKey(user);

        if (ownerKey is null)
        {
            return Results.Forbid();
        }

        var (quote, errors) = await service.CreateAsync(
            request.Author, request.Text, cancellationToken, ownerKey);

        if (quote is null)
        {
            return Results.ValidationProblem(errors
                .GroupBy(error => error.Field)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.Message).ToArray()));
        }

        return Results.Ok(quote);
    }

    private static async Task<IResult> GetQuoteByIdAsync(
    int id,
    QuoteService service,
    CancellationToken cancellationToken)
    {
        var quote = await service.GetByIdAsync(id, cancellationToken);

        if (quote is null)
        {
            return Results.NotFound();
        }

        return Results.Ok(quote);
    }

    private static async Task<IResult> DeleteQuoteAsync(
    int id,
    QuoteService service,
    ClaimsPrincipal user,
    IAuthorizationService authorization,
    CancellationToken cancellationToken)
{
    var quote = await service.GetByIdAsync(id, cancellationToken);

    if (quote is null)
    {
        return Results.NotFound();
    }

    var result = await authorization.AuthorizeAsync(
        user, quote, "can-delete-quote");

    if (!result.Succeeded)
    {
        return Results.Forbid();
    }

    var deleted = await service.DeleteAsync(id, cancellationToken);
    return deleted ? Results.NoContent() : Results.NotFound();
}

}