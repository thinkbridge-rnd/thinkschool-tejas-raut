namespace QuotesApi.Tests;
using QuotesApi.Services;
using Xunit;

public class CollectionClockTests
{
    [Fact]
    public void AddItem_StoresTimeFromFakeClock()
    {
        var fixedTime = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        IClock clock = new FakeClock(fixedTime);
        var collection = new Collection("My Quotes", ownerId: 1);

        collection.AddItem(quoteId: 3, addedAtUtc: clock.UtcNow.UtcDateTime);

        var item = Assert.Single(collection.Items);
        Assert.Equal(fixedTime.UtcDateTime, item.AddedAt);
    }

    private sealed class FakeClock(DateTimeOffset fixedTime) : IClock
    {
        public DateTimeOffset UtcNow => fixedTime;
    }
}
