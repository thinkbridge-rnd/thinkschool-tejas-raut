using Microsoft.EntityFrameworkCore;

public static class CollectionEndpoints
{
    public static void MapCollectionEndpoints(this WebApplication app)
    {
        var collections = app.MapGroup("/collections");

        collections.MapPost("/", CreateCollection).RequireAuthorization();
        collections.MapPost("/{id:int}/items/{quoteId:int}", AddQuote).RequireAuthorization();
        collections.MapDelete("/{id:int}/items/{quoteId:int}", RemoveQuote).RequireAuthorization();
    }

    private static async Task<IResult> CreateCollection(
        CreateCollectionRequest request,
        ICollectionRepository repository,
        CancellationToken cancellationToken)
    {
        Collection collection;

        try
        {
            collection = new Collection(request.Name, request.OwnerId);
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(ex.Message);
        }

        await repository.Add(collection, cancellationToken);
        return Results.Json(collection, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> AddQuote(
        int id,
        int quoteId,
        ICollectionRepository repository,
        QuotesDbContext db,
        CollectionService service,
        CancellationToken cancellationToken)
    {
        var collection = await repository.GetById(id, cancellationToken);

        if (collection is null)
        {
            return Results.NotFound("Collection not found.");
        }

        if (!await db.Quotes.AnyAsync(quote => quote.Id == quoteId,cancellationToken))
        {
            return Results.NotFound("Quote not found.");
        }

        try
        {
            service.AddQuote(collection, quoteId);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Problem(
            detail: ex.Message,
            statusCode: StatusCodes.Status400BadRequest);
        }

        await repository.Update(collection, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveQuote(
        int id,
        int quoteId,
        ICollectionRepository repository,
        CancellationToken cancellationToken)
    {
        var collection = await repository.GetById(id, cancellationToken);

        if (collection is null)
        {
            return Results.NotFound();
        }

        try
        {
            collection.RemoveItem(quoteId);
        }
        catch (InvalidOperationException)
        {
            return Results.NotFound();
        }

        await repository.Update(collection, cancellationToken);
        return Results.NoContent();
    }

    public sealed record CreateCollectionRequest(string Name, int OwnerId);
}