using FluentAssertions;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

public class CollectionServiceTests
{
    [Fact]
    public void AddQuote_WithValidQuote_StoresClockTime()
    {
        // Arrange
        var time = new DateTimeOffset(2026, 12, 8, 15, 30, 0, TimeSpan.FromHours(5.5));
        var clock = new FakeClock { UtcNow = time };
        var service = new CollectionService(clock);
        var collection = new Collection("Favorites", 1);

        // Act
        service.AddQuote(collection, 3);

        // Assert
        collection.Items.Should().ContainSingle()
            .Which.Should().Be(new CollectionItem(3, time.UtcDateTime));
    }

    [Fact]
    public void AddQuote_WhenClockAdvances_StoresEachCurrentTime()
    {
        // Arrange
        var firstTime = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        var clock = new FakeClock { UtcNow = firstTime };
        var service = new CollectionService(clock);
        var collection = new Collection("Favorites", 1);

        // Act
        service.AddQuote(collection, 3);
        clock.UtcNow = firstTime.AddMinutes(1);
        service.AddQuote(collection, 4);

        // Assert
        collection.Items.Should().Equal(
            new CollectionItem(3, firstTime.UtcDateTime),
            new CollectionItem(4, firstTime.AddMinutes(1).UtcDateTime));
    }

    [Fact]
    public void AddQuote_WithDuplicateQuote_Throws()
    {
        // Arrange
        var clock = new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero) };
        var service = new CollectionService(clock);
        var collection = new Collection("Favorites", 1);
        collection.AddItem(3, clock.UtcNow.UtcDateTime);

        // Act
        Action act = () => service.AddQuote(collection, 3);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("This quote is already in the collection.");
        collection.Items.Should().ContainSingle();
    }

    [Fact]
    public void AddQuote_WithFullCollection_Throws()
    {
        // Arrange
        var clock = new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero) };
        var service = new CollectionService(clock);
        var collection = new Collection("Favorites", 1);
        for (var id = 1; id <= 50; id++)
        {
            collection.AddItem(id, clock.UtcNow.UtcDateTime);
        }

        // Act
        Action act = () => service.AddQuote(collection, 51);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("A collection can contain at most 50 quotes.");
        collection.Items.Should().HaveCount(50);
    }

    private sealed class FakeClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}
