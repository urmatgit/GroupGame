using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Xunit;

namespace GroupGame.UnitTests.Games;

/// <summary>
/// Game lifecycle and participation invariants that the games/promotion handlers rely on:
/// recruitment status, cancellation deadlines, rating window and the FIFO promotion rules.
/// </summary>
public sealed class GamesDomainRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static Game NewGame(GameStatus status = GameStatus.Open, int maxPlayers = 4,
        int cancellationDeadlineHours = 3) => new()
    {
        OrganizerId = Guid.NewGuid(),
        SportId = Guid.NewGuid(),
        Name = "Тестовая игра",
        StartDateTimeUtc = Now.AddHours(6),
        EndDateTimeUtc = Now.AddHours(8),
        TimeZoneId = "Europe/Moscow",
        MaxPlayers = maxPlayers,
        CancellationDeadlineHours = cancellationDeadlineHours,
        Status = status
    };

    private static GameParticipant Participant(ParticipantStatus status, int? queuePosition = null,
        DateTimeOffset? joinedAt = null, Guid? userId = null) => new()
    {
        GameId = Guid.NewGuid(),
        UserId = userId ?? Guid.NewGuid(),
        Status = status,
        QueuePosition = queuePosition,
        JoinedAt = joinedAt ?? Now
    };

    [Fact]
    public void AcceptsParticipants_TrueOnlyForOpenOrFullBeforeStart()
    {
        var game = NewGame();
        Assert.True(game.AcceptsParticipants(Now));

        game.Status = GameStatus.Full;
        Assert.True(game.AcceptsParticipants(Now));

        foreach (var status in new[]
                 {
                     GameStatus.Draft, GameStatus.InProgress, GameStatus.Completed, GameStatus.Cancelled
                 })
        {
            var other = NewGame(status);
            Assert.False(other.AcceptsParticipants(Now));
        }

        var started = NewGame();
        started.StartDateTimeUtc = Now;
        Assert.False(started.AcceptsParticipants(Now));
    }

    [Theory]
    [InlineData(0, GameStatus.Open)]
    [InlineData(3, GameStatus.Open)]
    [InlineData(4, GameStatus.Full)]
    [InlineData(10, GameStatus.Full)]
    public void CalculateStatus_DerivesFullFromMainCount(int mainCount, GameStatus expected)
    {
        var game = NewGame(maxPlayers: 4);
        Assert.Equal(expected, game.CalculateStatus(mainCount));
    }

    [Fact]
    public void CalculateStatus_DoesNotOverwriteTerminalStatuses()
    {
        foreach (var status in new[]
                 {
                     GameStatus.Cancelled, GameStatus.Completed, GameStatus.InProgress, GameStatus.Draft
                 })
        {
            var game = NewGame(status);
            Assert.Equal(status, game.CalculateStatus(0));
            Assert.Equal(status, game.CalculateStatus(99));
        }
    }

    [Fact]
    public void CancellationDeadline_IsStartMinusConfiguredHours()
    {
        var game = NewGame(cancellationDeadlineHours: 5);
        Assert.Equal(Now.AddHours(1), game.CancellationDeadline);
        Assert.True(game.IsSelfCancellationAllowed(Now));
        Assert.False(game.IsSelfCancellationAllowed(Now.AddHours(2)));
    }

    [Fact]
    public void RatingsAreOpen_RequiresCompletedStatus_AndWindow()
    {
        var game = NewGame(GameStatus.Completed);
        game.CompletedAt = Now;
        game.RatingsOpenAt = null;

        Assert.False(game.RatingsAreOpen(Now.AddHours(47), 48));
        Assert.True(game.RatingsAreOpen(Now.AddHours(48), 48));

        game.Status = GameStatus.InProgress;
        Assert.False(game.RatingsAreOpen(Now.AddHours(100), 48));
    }

    [Fact]
    public void DecideInitialStatus_UsesFreeMainPlaceFirst()
    {
        Assert.Equal(ParticipantStatus.Main, ParticipationRules.DecideInitialStatus(0, 12));
        Assert.Equal(ParticipantStatus.Main, ParticipationRules.DecideInitialStatus(11, 12));
        Assert.Equal(ParticipantStatus.Waitlist, ParticipationRules.DecideInitialStatus(12, 12));
        Assert.Equal(ParticipantStatus.Waitlist, ParticipationRules.DecideInitialStatus(13, 12));
    }

    [Fact]
    public void NextQueuePosition_ContinuesAfterLastWaitlistPosition()
    {
        var participants = new[]
        {
            Participant(ParticipantStatus.Main),
            Participant(ParticipantStatus.Waitlist, 1),
            Participant(ParticipantStatus.Waitlist, 3),
            Participant(ParticipantStatus.Cancelled)
        };

        Assert.Equal(4, ParticipationRules.NextQueuePosition(participants));
        Assert.Equal(1, ParticipationRules.NextQueuePosition(Array.Empty<GameParticipant>()));
    }

    [Fact]
    public void SelectNextForPromotion_SkipsBlacklistedUsers_AndHonoursFifoOrder()
    {
        var first = Participant(ParticipantStatus.Waitlist, 1);
        var second = Participant(ParticipantStatus.Waitlist, 2);
        var third = Participant(ParticipantStatus.Waitlist, 3);
        var participants = new[] { first, second, third };

        var promoted = ParticipationRules.SelectNextForPromotion(participants, new[] { first.UserId });
        Assert.Same(second, promoted);

        var nobody = ParticipationRules.SelectNextForPromotion(participants,
            new[] { first.UserId, second.UserId, third.UserId });
        Assert.Null(nobody);
    }

    [Fact]
    public void NormalizeQueuePositions_CompactsDenseSequence_AndIgnoresMainList()
    {
        var main = Participant(ParticipantStatus.Main);
        var third = Participant(ParticipantStatus.Waitlist, 7);
        var first = Participant(ParticipantStatus.Waitlist, 2, Now.AddMinutes(-10));
        var second = Participant(ParticipantStatus.Waitlist, 4);
        var participants = new[] { main, third, first, second };

        ParticipationRules.NormalizeQueuePositions(participants);

        Assert.Null(main.QueuePosition);
        Assert.Equal(1, first.QueuePosition);
        Assert.Equal(2, second.QueuePosition);
        Assert.Equal(3, third.QueuePosition);
    }

    /// <summary>Acceptance criterion: leaving a main-list place promotes exactly one waitlist user.</summary>
    [Fact]
    public void LeavingMainPromotesExactlyOneUserLeavingQueueDense()
    {
        var leaving = Participant(ParticipantStatus.Main);
        var remainingMain = Participant(ParticipantStatus.Main);
        var firstWaitlist = Participant(ParticipantStatus.Waitlist, 1);
        var secondWaitlist = Participant(ParticipantStatus.Waitlist, 2);
        var participants = new List<GameParticipant>
        {
            leaving, remainingMain, firstWaitlist, secondWaitlist
        };

        // A leave cancels one main participant...
        leaving.Status = ParticipantStatus.Cancelled;
        leaving.QueuePosition = null;

        var promoted = ParticipationRules.SelectNextForPromotion(participants)!;
        promoted.Status = ParticipantStatus.Main;
        promoted.QueuePosition = null;
        ParticipationRules.NormalizeQueuePositions(participants);

        Assert.Equal(2, participants.Count(p => p.Status == ParticipantStatus.Main));
        Assert.Single(participants.Where(p => p.Status == ParticipantStatus.Waitlist));
        Assert.Equal(1, secondWaitlist.QueuePosition);
        Assert.Equal(ParticipantStatus.Main, firstWaitlist.Status);
    }

    [Fact]
    public void Waitlist_IsOrderedByJoinTimeWhenReliabilityEqual()
    {
        var later = Participant(ParticipantStatus.Waitlist, 1, Now);
        var earlier = Participant(ParticipantStatus.Waitlist, 1, Now.AddMinutes(-5));
        var withoutPosition = Participant(ParticipantStatus.Waitlist, null, Now.AddMinutes(-10));

        var ordered = ParticipationRules.OrderWaitlist(new[] { later, withoutPosition, earlier });

        Assert.Equal(new[] { withoutPosition, earlier, later }, ordered);
    }
}
