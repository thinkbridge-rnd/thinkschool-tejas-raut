using FluentAssertions;
using NSubstitute;
using QuotesApi.Services;

namespace Quotes.Tests.Unit;

public class JwtAuthTests
{
    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenRotatedTokenIsReused_RevokesDescendants()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, ReplacedByToken = "B" };
        var second = new RefreshToken { Token = "B", UserId = 7, ReplacedByToken = "C" };
        var third = new RefreshToken { Token = "C", UserId = 7 };
        using var cancellation = new CancellationTokenSource();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();
        lookup("B", 7, cancellation.Token).Returns(second);
        lookup("C", 7, cancellation.Token).Returns(third);

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(0, previous, now, lookup, cancellation.Token);

        // Assert
        detected.Should().BeTrue();
        previous.RevokedAt.Should().BeNull();
        second.RevokedAt.Should().Be(now);
        third.RevokedAt.Should().Be(now);
        var calls = lookup.ReceivedCalls().ToList();
        calls.Should().HaveCount(2);
        calls[0].GetArguments().Should().Equal("B", 7, cancellation.Token);
        calls[1].GetArguments().Should().Equal("C", 7, cancellation.Token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task HandleRefreshTokenReuseAsync_WhenRotationFailsWithoutReplacement_RejectsWithoutReuse(int state)
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        RefreshToken? previous = state switch
        {
            0 => null,
            1 => new RefreshToken { Token = "A", UserId = 7, RevokedAt = now.AddDays(-1), ExpiresAt = now.AddDays(1) },
            2 => new RefreshToken { Token = "A", UserId = 7, ExpiresAt = now.AddDays(-1) },
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        using var cancellation = new CancellationTokenSource();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(0, previous, now, lookup, cancellation.Token);

        // Assert
        detected.Should().BeFalse();
        lookup.ReceivedCalls().Should().BeEmpty();
        if (previous is not null)
        {
            previous.RevokedAt.Should().Be(state == 1 ? now.AddDays(-1) : null);
            previous.ReplacedByToken.Should().BeNull();
        }
    }

    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenRotationSucceeds_DoesNotDetectReuse()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, RevokedAt = now, ReplacedByToken = "B" };
        using var cancellation = new CancellationTokenSource();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(1, previous, now, lookup, cancellation.Token);

        // Assert
        detected.Should().BeFalse();
        previous.RevokedAt.Should().Be(now);
        lookup.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenDescendantAlreadyRevoked_PreservesRevocationTime()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, ReplacedByToken = "B" };
        var second = new RefreshToken { Token = "B", UserId = 7, RevokedAt = now.AddDays(-1), ReplacedByToken = "C" };
        var third = new RefreshToken { Token = "C", UserId = 7 };
        using var cancellation = new CancellationTokenSource();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();
        lookup("B", 7, cancellation.Token).Returns(second);
        lookup("C", 7, cancellation.Token).Returns(third);

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(0, previous, now, lookup, cancellation.Token);

        // Assert
        detected.Should().BeTrue();
        second.RevokedAt.Should().Be(now.AddDays(-1));
        third.RevokedAt.Should().Be(now);
        var calls = lookup.ReceivedCalls().ToList();
        calls.Should().HaveCount(2);
        calls[0].GetArguments().Should().Equal("B", 7, cancellation.Token);
        calls[1].GetArguments().Should().Equal("C", 7, cancellation.Token);
    }

    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenReplacementBelongsToAnotherUser_DoesNotRevokeIt()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, ReplacedByToken = "B" };
        var otherUsersToken = new RefreshToken { Token = "B", UserId = 8 };
        using var cancellation = new CancellationTokenSource();
        var calls = new List<(string Hash, int UserId, CancellationToken Token)>();
        Task<RefreshToken?> Lookup(string hash, int userId, CancellationToken token)
        {
            calls.Add((hash, userId, token));
            return Task.FromResult<RefreshToken?>(
                hash == otherUsersToken.Token && userId == otherUsersToken.UserId ? otherUsersToken : null);
        }

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(0, previous, now, Lookup, cancellation.Token);

        // Assert
        detected.Should().BeTrue();
        otherUsersToken.RevokedAt.Should().BeNull();
        calls.Should().Equal(("B", previous.UserId, cancellation.Token));
    }

    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenReplacementIsMissing_StopsTraversal()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, ReplacedByToken = "missing" };
        var unrelated = new RefreshToken { Token = "unrelated", UserId = 7 };
        using var cancellation = new CancellationTokenSource();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();
        lookup("missing", 7, cancellation.Token).Returns((RefreshToken?)null);

        // Act
        var detected = await JwtAuth.HandleRefreshTokenReuseAsync(0, previous, now, lookup, cancellation.Token);

        // Assert
        detected.Should().BeTrue();
        previous.RevokedAt.Should().BeNull();
        unrelated.RevokedAt.Should().BeNull();
        var calls = lookup.ReceivedCalls().ToList();
        calls.Should().ContainSingle();
        calls[0].GetArguments().Should().Equal("missing", 7, cancellation.Token);
    }

    [Fact]
    public async Task HandleRefreshTokenReuseAsync_WhenLookupIsCancelled_PropagatesCancellation()
    {
        // Arrange
        var now = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        var previous = new RefreshToken { Token = "A", UserId = 7, ReplacedByToken = "B" };
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var lookup = Substitute.For<Func<string, int, CancellationToken, Task<RefreshToken?>>>();
        lookup("B", 7, cancellation.Token).Returns(Task.FromCanceled<RefreshToken?>(cancellation.Token));

        // Act
        Func<Task> act = async () => await JwtAuth.HandleRefreshTokenReuseAsync(
            0, previous, now, lookup, cancellation.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        var calls = lookup.ReceivedCalls().ToList();
        calls.Should().ContainSingle();
        calls[0].GetArguments().Should().Equal("B", 7, cancellation.Token);
    }
}
