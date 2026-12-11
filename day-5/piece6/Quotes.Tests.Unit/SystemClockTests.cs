using FluentAssertions;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

// Every other test replaces IClock with a fake, so this is the only check on the real clock.
public class SystemClockTests
{
    [Fact]
    public void UtcNow_ReturnsCurrentUtcTime()
    {
        // Arrange
        var clock = new SystemClock();
        var before = DateTimeOffset.UtcNow;

        // Act
        var now = clock.UtcNow;

        // Assert
        var after = DateTimeOffset.UtcNow;
        now.Offset.Should().Be(TimeSpan.Zero);
        now.Should().BeOnOrAfter(before).And.BeOnOrBefore(after);
    }
}
