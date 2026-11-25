using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using Xunit;

namespace GroupGame.UnitTests.Rules;

/// <summary>
/// Game lifecycle rules: the recruitment status, deadlines and rating-window visibility are computed
/// by the server only (clients must never submit them).
/// </summary>
public sealed class GameRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    private static Game NewGame(
        GameStatus status = GameStatus.Open,
        int maxPlayers = 12,
        DateTimeOffset? start = null,
        int durationMinutes = 120,
        decimal price = 500m,
        int cancellationDeadlineHours = 3,
        DateTimeOffset? completedAt = null,
        DateTimeOffset? ratingsOpenAt = null) => new()
    {
        Name = "Волейбол",
        OrganizerId = Guid.NewGuid(),
        SportId = Guid.NewGuid(),
        StartDateTimeUtc = start ?? Now.AddDays(2),
        EndDateTimeUtc = (start ?? Now.AddDays(2)).AddMinutes(durationMinutes),
        MaxPlayers = maxPlayers,
        PriceAmount = price,
        Currency = "RUB",
        Status = status,
        CancellationDeadlineHours = cancellationDeadlineHours,
        CompletedAt = completedAt,
        RatingsOpenAt = ratingsOpenAt
    };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(11)]
    public void CalculateStatus_WhilePlacesAvailable_IsOpen(int mainCount)
    {
        var game = NewGame(maxPlayers: 12);

        Assert.Equal(GameStatus.Open, game.CalculateStatus(mainCount));
    }

    [Theory]
    [InlineData(12)]
    [InlineData(13)]
    public void CalculateStatus_WhenMainListFilled_IsFull(int mainCount)
    {
        var game = NewGame(maxPlayers: 12);

        Assert.Equal(GameStatus.Full, game.CalculateStatus(mainCount));
    }

    [Theory]
    [InlineData(GameStatus.Cancelled)]
    [InlineData(GameStatus.Completed)]
    [InlineData(GameStatus.InProgress)]
    [InlineData(GameStatus.Draft)]
    public void CalculateStatus_ForTerminalStatuses_IsNotOverwritten(GameStatus status)
    {
        var game = NewGame(status: status, maxPlayers: 12);

        Assert.Equal(status, game.CalculateStatus(0));   // even when empty
        Assert.Equal(status, game.CalculateStatus(12));  // and when full
    }

    [Fact]
    public void CalculateStatus_DoesNotMutateTheEntity()
    {
        var game = NewGame();

        game.CalculateStatus(12);

        Assert.Equal(GameStatus.Open, game.Status);
    }

    [Fact]
    public void DurationMinutes_IsComputedFromUtcBounds()
    {
        var start = Now.AddDays(1);
        var game = NewGame(start: start, durationMinutes: 90);

        Assert.Equal(90, game.DurationMinutes);
    }

    [Fact]
    public void CancellationDeadline_IsStartMinusConfiguredHours()
    {
        var start = Now.AddDays(2);
        var game = NewGame(start: start, cancellationDeadlineHours: 5);

        Assert.Equal(start.AddHours(-5), game.CancellationDeadline);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-100, true)]
    [InlineData(0.01, false)]
    [InlineData(500, false)]
    public void IsFree_DependsOnPrice(decimal price, bool expected)
    {
        Assert.Equal(expected, NewGame(price: price).IsFree);
    }

    [Fact]
    public void HasStarted_ComparesStartWithNow()
    {
        var start = Now.AddHours(1);

        Assert.False(NewGame(start: start).HasStarted(Now));
        Assert.True(NewGame(start: start).HasStarted(Now.AddHours(1)));
    }

    [Fact]
    public void IsFinished_ComparesEndWithNow()
    {
        var start = Now.AddHours(-1);

        Assert.False(NewGame(start: start, durationMinutes: 120).IsFinished(Now));
        Assert.True(NewGame(start: start, durationMinutes: 120).IsFinished(Now.AddHours(2)));
    }

    [Theory]
    [InlineData(GameStatus.Open, 1, true)]
    [InlineData(GameStatus.Full, 1, true)]
    [InlineData(GameStatus.Draft, 1, false)]
    [InlineData(GameStatus.Cancelled, 1, false)]
    [InlineData(GameStatus.Completed, 1, false)]
    [InlineData(GameStatus.InProgress, 1, false)]
    public void AcceptsParticipants_OnlyForOpenOrFullGamesInTheFuture(GameStatus status, int hoursToStart,
        bool expected)
    {
        var game = NewGame(status: status, start: Now.AddHours(hoursToStart));

        Assert.Equal(expected, game.AcceptsParticipants(Now));
    }

    [Fact]
    public void AcceptsParticipants_IsFalseWhenGameAlreadyStarted()
    {
        var game = NewGame(start: Now.AddMinutes(-1));

        Assert.False(game.AcceptsParticipants(Now));
    }

    [Fact]
    public void IsSelfCancellationAllowed_IsTrueBeforeDeadline()
    {
        var game = NewGame(start: Now.AddHours(4), cancellationDeadlineHours: 3);

        Assert.True(game.IsSelfCancellationAllowed(Now));
    }

    [Fact]
    public void IsSelfCancellationAllowed_IsFalseAfterDeadline()
    {
        var game = NewGame(start: Now.AddHours(2), cancellationDeadlineHours: 3);

        Assert.False(game.IsSelfCancellationAllowed(Now));
    }

    [Fact]
    public void IsSelfCancellationAllowed_IsFalseExactlyAtDeadline()
    {
        var game = NewGame(start: Now.AddHours(3), cancellationDeadlineHours: 3);

        Assert.False(game.IsSelfCancellationAllowed(Now));
    }

    [Fact]
    public void IsCancelled_ReflectsStatus()
    {
        Assert.True(NewGame(status: GameStatus.Cancelled).IsCancelled);
        Assert.False(NewGame(status: GameStatus.Open).IsCancelled);
    }

    [Theory]
    [InlineData(GameStatus.Draft)]
    [InlineData(GameStatus.Open)]
    [InlineData(GameStatus.Full)]
    [InlineData(GameStatus.InProgress)]
    [InlineData(GameStatus.Cancelled)]
    public void RatingsAreOpen_IsFalseUntilGameCompleted(GameStatus status)
    {
        var game = NewGame(status: status, completedAt: Now.AddDays(-10), ratingsOpenAt: Now.AddDays(-9));

        Assert.False(game.RatingsAreOpen(Now, 48));
    }

    [Fact]
    public void RatingsAreOpen_UsesCompletedAtPlusWindow()
    {
        // completed = now-49h, window 48h => openedAt = now-1h; `now >= openedAt` is the contract.
        var completed = Now.AddHours(-49);

        Assert.False(NewGame(GameStatus.Completed, completedAt: completed).RatingsAreOpen(Now.AddHours(-2), 48));
        Assert.True(NewGame(GameStatus.Completed, completedAt: completed).RatingsAreOpen(Now.AddHours(1), 48));
    }

    [Fact]
    public void RatingsAreOpen_PrefersExplicitRatingsOpenAt()
    {
        // Explicit window is still in the future, so ratings stay hidden even though the default window passed.
        var game = NewGame(GameStatus.Completed,
            completedAt: Now.AddHours(-100),
            ratingsOpenAt: Now.AddHours(5));

        Assert.False(game.RatingsAreOpen(Now, 48));
    }

    [Fact]
    public void RatingsAreOpen_IsFalseForCompletedGameWithoutAnyTimestamp()
    {
        var game = NewGame(GameStatus.Completed, completedAt: null, ratingsOpenAt: null);

        Assert.False(game.RatingsAreOpen(Now, 48));
    }

    [Fact]
    public void RatingsAreOpen_WhenExplicitTimestampPassed_IsTrue()
    {
        var game = NewGame(GameStatus.Completed, completedAt: Now.AddHours(-100), ratingsOpenAt: Now.AddHours(-1));

        Assert.True(game.RatingsAreOpen(Now, 48));
    }

    [Theory]
    [InlineData(ParticipantStatus.Main, true)]
    [InlineData(ParticipantStatus.Waitlist, true)]
    [InlineData(ParticipantStatus.Cancelled, false)]
    [InlineData(ParticipantStatus.Removed, false)]
    public void GameParticipant_IsActive_OnlyForMainAndWaitlist(ParticipantStatus status, bool expected)
    {
        Assert.Equal(expected, new GameParticipant { Status = status }.IsActive);
    }
}
