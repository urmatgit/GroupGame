using GroupGame.Domain.Entities;
using GroupGame.Domain.Enums;
using GroupGame.Domain.Rules;
using Xunit;

namespace GroupGame.UnitTests.Rules;

/// <summary>
/// Acceptance criterion "exactly one promotion" and the Main/Waitlist FIFO rules are pure domain
/// logic, so they are covered here without a database (fast, deterministic).
/// </summary>
public sealed class ParticipationRulesTests
{
    private static readonly DateTimeOffset BaseJoinedAt = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static GameParticipant Participant(ParticipantStatus status, int? queue = null,
        Guid? userId = null, DateTimeOffset? joinedAt = null, int reliability = 100,
        int guestCount = 0) => new()
    {
        UserId = userId ?? Guid.NewGuid(),
        Status = status,
        QueuePosition = queue,
        JoinedAt = joinedAt ?? BaseJoinedAt,
        GuestCount = guestCount,
        User = new User { Reliability = reliability }
    };

    [Theory]
    [InlineData(0, 12)]
    [InlineData(1, 12)]
    [InlineData(11, 12)]
    [InlineData(0, 1)]
    public void DecideInitialStatus_WhenPlaceAvailable_ReturnsMain(int occupied, int maxPlayers)
    {
        Assert.Equal(ParticipantStatus.Main, ParticipationRules.DecideInitialStatus(occupied, maxPlayers));
    }

    [Theory]
    [InlineData(12, 12)]
    [InlineData(13, 12)]
    [InlineData(0, 0)]
    public void DecideInitialStatus_WhenNoPlaceLeft_ReturnsWaitlist(int occupied, int maxPlayers)
    {
        Assert.Equal(ParticipantStatus.Waitlist, ParticipationRules.DecideInitialStatus(occupied, maxPlayers));
    }

    [Fact]
    public void NextQueuePosition_WhenWaitlistEmpty_ReturnsOne()
    {
        var participants = new[]
        {
            Participant(ParticipantStatus.Main),
            Participant(ParticipantStatus.Main)
        };

        Assert.Equal(1, ParticipationRules.NextQueuePosition(participants));
    }

    [Fact]
    public void NextQueuePosition_IgnoresMainList_AndReturnsMaxPlusOne()
    {
        var participants = new[]
        {
            Participant(ParticipantStatus.Main),
            Participant(ParticipantStatus.Waitlist, queue: 1),
            Participant(ParticipantStatus.Waitlist, queue: 4),
            Participant(ParticipantStatus.Waitlist, queue: 2),
            Participant(ParticipantStatus.Cancelled, queue: 9)
        };

        Assert.Equal(5, ParticipationRules.NextQueuePosition(participants));
    }

    [Fact]
    public void NextQueuePosition_IgnoresWaitlistRowsWithoutPosition()
    {
        var participants = new[]
        {
            Participant(ParticipantStatus.Waitlist, queue: null),
            Participant(ParticipantStatus.Waitlist, queue: 2)
        };

        Assert.Equal(3, ParticipationRules.NextQueuePosition(participants));
    }

    [Fact]
    public void OrderWaitlist_OrdersByReliabilityDescendingThenJoinedAtAscending()
    {
        var late = BaseJoinedAt.AddMinutes(10);
        var highEarlier = Participant(ParticipantStatus.Waitlist, queue: 2, joinedAt: BaseJoinedAt, reliability: 100);
        var highLater = Participant(ParticipantStatus.Waitlist, queue: 1, joinedAt: late, reliability: 100);
        var lowEarlier = Participant(ParticipantStatus.Waitlist, queue: 1, joinedAt: BaseJoinedAt, reliability: 80);
        var lowLater = Participant(ParticipantStatus.Waitlist, queue: 1, joinedAt: BaseJoinedAt.AddMinutes(5), reliability: 90);

        var ordered = ParticipationRules.OrderWaitlist(new[] { lowEarlier, highLater, lowLater, highEarlier });

        Assert.Equal(new[] { highEarlier.UserId, highLater.UserId, lowLater.UserId, lowEarlier.UserId },
            ordered.Select(p => p.UserId).ToArray());
    }

    [Fact]
    public void SelectDisplacedByReliability_PicksLowestReliabilityNonOrganizer()
    {
        var organizerId = Guid.NewGuid();
        var organizer = Participant(ParticipantStatus.Main, userId: organizerId, reliability: 70);
        var low = Participant(ParticipantStatus.Main, reliability: 80, joinedAt: BaseJoinedAt);
        var lower = Participant(ParticipantStatus.Main, reliability: 60, joinedAt: BaseJoinedAt.AddMinutes(1));
        var newestLow = Participant(ParticipantStatus.Main, reliability: 60, joinedAt: BaseJoinedAt.AddMinutes(2));

        var displaced = ParticipationRules.SelectDisplacedByReliability(
            new[] { organizer, low, lower, newestLow }, organizerId, 100);

        Assert.Same(newestLow, displaced);
    }

    [Fact]
    public void SelectDisplacedByReliability_NewcomerBelow100_ReturnsNull()
    {
        var organizerId = Guid.NewGuid();
        var low = Participant(ParticipantStatus.Main, reliability: 80);
        Assert.Null(ParticipationRules.SelectDisplacedByReliability(new[] { low }, organizerId, 90));
    }

    [Fact]
    public void SelectDisplacedByReliability_DoesNotDisplaceParticipantWithGuests()
    {
        var organizerId = Guid.NewGuid();
        var withGuests = Participant(ParticipantStatus.Main, reliability: 50, guestCount: 2);
        Assert.Null(ParticipationRules.SelectDisplacedByReliability(new[] { withGuests }, organizerId, 100));
    }

    [Fact]
    public void OrderWaitlist_ExcludesMainCancelledAndRemoved()
    {
        var waitlist = Participant(ParticipantStatus.Waitlist, queue: 1);
        var main = Participant(ParticipantStatus.Main);
        var cancelled = Participant(ParticipantStatus.Cancelled);
        var removed = Participant(ParticipantStatus.Removed);

        var ordered = ParticipationRules.OrderWaitlist(new[] { main, cancelled, waitlist, removed });

        Assert.Single(ordered);
        Assert.Same(waitlist, ordered[0]);
    }

    [Fact]
    public void SelectNextForPromotion_WhenWaitlistEmpty_ReturnsNull()
    {
        var participants = new[] { Participant(ParticipantStatus.Main) };

        Assert.Null(ParticipationRules.SelectNextForPromotion(participants));
    }

    [Fact]
    public void SelectNextForPromotion_ReturnsFirstInFifoOrder()
    {
        var first = Participant(ParticipantStatus.Waitlist, queue: 1);
        var second = Participant(ParticipantStatus.Waitlist, queue: 2);

        var selected = ParticipationRules.SelectNextForPromotion(new[] { second, first });

        Assert.Same(first, selected);
    }

    [Fact]
    public void SelectNextForPromotion_SkipsBlockedUser()
    {
        var blocked = Participant(ParticipantStatus.Waitlist, queue: 1);
        var allowed = Participant(ParticipantStatus.Waitlist, queue: 2);

        var selected = ParticipationRules.SelectNextForPromotion(
            new[] { blocked, allowed }, new[] { blocked.UserId });

        Assert.Same(allowed, selected);
        Assert.NotEqual(blocked.UserId, selected!.UserId);
    }

    [Fact]
    public void SelectNextForPromotion_WhenAllBlocked_ReturnsNull()
    {
        var first = Participant(ParticipantStatus.Waitlist, queue: 1);
        var second = Participant(ParticipantStatus.Waitlist, queue: 2);

        var selected = ParticipationRules.SelectNextForPromotion(
            new[] { first, second }, new[] { first.UserId, second.UserId });

        Assert.Null(selected);
    }

    [Fact]
    public void SelectNextForPromotion_NullBlacklist_BehavesAsEmpty()
    {
        var first = Participant(ParticipantStatus.Waitlist, queue: 1);

        var selected = ParticipationRules.SelectNextForPromotion(new[] { first }, null);

        Assert.Same(first, selected);
    }

    [Fact]
    public void NormalizeQueuePositions_CompactsGapsToDenseSequence()
    {
        var a = Participant(ParticipantStatus.Waitlist, queue: 1);
        var b = Participant(ParticipantStatus.Waitlist, queue: 5);
        var c = Participant(ParticipantStatus.Waitlist, queue: 9);

        ParticipationRules.NormalizeQueuePositions(new[] { a, b, c });

        Assert.Equal(1, a.QueuePosition);
        Assert.Equal(2, b.QueuePosition);
        Assert.Equal(3, c.QueuePosition);
    }

    [Fact]
    public void NormalizeQueuePositions_AfterPromotion_ShiftsQueueDown()
    {
        var promoted = Participant(ParticipantStatus.Main); // moved out of the waitlist
        var b = Participant(ParticipantStatus.Waitlist, queue: 2);
        var c = Participant(ParticipantStatus.Waitlist, queue: 3);

        ParticipationRules.NormalizeQueuePositions(new[] { promoted, b, c });

        Assert.Equal(1, b.QueuePosition);
        Assert.Equal(2, c.QueuePosition);
    }

    [Fact]
    public void NormalizeQueuePositions_DoesNotTouchMainParticipants()
    {
        var main = Participant(ParticipantStatus.Main, queue: 7);
        var waitlist = Participant(ParticipantStatus.Waitlist, queue: 3);

        ParticipationRules.NormalizeQueuePositions(new[] { main, waitlist });

        Assert.Equal(7, main.QueuePosition);
        Assert.Equal(1, waitlist.QueuePosition);
    }

    [Fact]
    public void NormalizeQueuePositions_OnEmptyCollection_DoesNotThrow()
    {
        var exception = Record.Exception(() =>
            ParticipationRules.NormalizeQueuePositions(Array.Empty<GameParticipant>()));

        Assert.Null(exception);
    }

    [Fact]
    public void NormalizeQueuePositions_PreservesFifoOrder()
    {
        var first = Participant(ParticipantStatus.Waitlist, queue: 2, joinedAt: BaseJoinedAt);
        var second = Participant(ParticipantStatus.Waitlist, queue: 3, joinedAt: BaseJoinedAt.AddMinutes(1));

        ParticipationRules.NormalizeQueuePositions(new[] { second, first });

        Assert.Equal(1, first.QueuePosition);
        Assert.Equal(2, second.QueuePosition);
    }

    [Fact]
    public void CancellationDeadline_IsStartMinusHours()
    {
        var start = new DateTimeOffset(2026, 5, 1, 18, 0, 0, TimeSpan.Zero);

        var deadline = ParticipationRules.CancellationDeadline(start, 3);

        Assert.Equal(start.AddHours(-3), deadline);
    }

    [Fact]
    public void DefaultConstants_MatchAcceptanceCriteria()
    {
        Assert.Equal(12, ParticipationRules.DefaultMaxPlayers);
        Assert.Equal(3, ParticipationRules.DefaultCancellationDeadlineHours);
    }
}
