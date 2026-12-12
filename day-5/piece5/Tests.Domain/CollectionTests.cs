using FluentAssertions;
using Xunit;

namespace Tests.Domain;

public class CollectionTests
{
    [Fact]
    public void Constructor_Throws_WhenNameIsEmpty()
    {
        Action act = () => new Collection("", ownerId: 1);

        act.Should().Throw<ArgumentException>().WithParameterName("name");
    }

    // A JSON body without "name" binds Name as null; it must be a 400, not a NullReferenceException.
    [Fact]
    public void Constructor_Throws_WhenNameIsNull()
    {
        Action act = () => new Collection(null!, ownerId: 1);

        act.Should().Throw<ArgumentException>().WithParameterName("name");
    }

    [Fact]
    public void Constructor_Throws_WhenNameExceeds80Characters()
    {
        var name = new string('a', 81);
        Action act = () => new Collection(name, ownerId: 1);

        act.Should().Throw<ArgumentException>().WithParameterName("name");
    }

    [Fact]
    public void AddItem_Throws_WhenAdding51stQuote()
    {
        var collection = new Collection("Favorites", ownerId: 1);
        var addedAt = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

        for (var id = 1; id <= 50; id++)
            collection.AddItem(id, addedAt);

        Action act = () => collection.AddItem(51, addedAt);
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("A collection can contain at most 50 quotes.");
    }

    [Fact]
    public void AddItem_Throws_WhenQuoteIdIsDuplicate()
    {
        var collection = new Collection("Favorites", ownerId: 1);
        var addedAt = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        collection.AddItem(3, addedAt);

        Action act = () => collection.AddItem(3, addedAt);
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("This quote is already in the collection.");
    }

    [Fact]
    public void RemoveItem_Throws_WhenQuoteDoesNotExist()
    {
        var collection = new Collection("Favorites", ownerId: 1);
        Action act = () => collection.RemoveItem(3);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RemoveItem_LeavesCollectionEmpty_WhenOnlyQuoteIsRemoved()
    {
        var collection = new Collection("Favorites", ownerId: 1);
        var addedAt = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        collection.AddItem(3, addedAt);

        collection.RemoveItem(3);

        collection.Items.Should().BeEmpty();
    }
}
