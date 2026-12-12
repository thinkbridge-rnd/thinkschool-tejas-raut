using System.Text.Json.Serialization;

public sealed record DomainError(string Field, string Message);

public sealed class Quote
{
    [JsonIgnore]
    public string? OwnerKey { get; private init; }
    public const int MaxAuthorLength = 200;
    public const int MaxTextLength = 1000;

    public int Id { get; private set; }
    public string Author { get; private set; } = string.Empty;
    public string Text { get; private init; } = string.Empty;

    [JsonIgnore]
    public bool IsDeleted { get; private set; }

    private Quote() { } // Used by EF Core.

    public static (Quote? Quote, IReadOnlyList<DomainError> Errors) Create(string? author, string? text,string? ownerKey = null)
    {
        var errors = new List<DomainError>();

        if (string.IsNullOrWhiteSpace(author))
            errors.Add(new("author", "Author is required."));
        else if (author.Length > MaxAuthorLength)
            errors.Add(new("author", $"Author must be 1–{MaxAuthorLength} characters."));

        if (string.IsNullOrWhiteSpace(text))
            errors.Add(new("text", "Quote text is required."));
        else if (text.Length > MaxTextLength)
            errors.Add(new("text", $"Quote text must be 1–{MaxTextLength} characters."));

        if (errors.Count > 0)
            return (null, errors);

        return (new Quote { Author = author!, Text = text!, OwnerKey = ownerKey}, errors);
    }

    public void Delete() => IsDeleted = true;
}
